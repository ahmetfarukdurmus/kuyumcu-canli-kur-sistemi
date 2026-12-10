# AltınKur — Gerçek Zamanlı Altın ve Döviz Kur Takip Sistemi

Kuyumculuk sektörüne özel geliştirilen, **3 saniyede bir** güncellenen gerçek zamanlı Altın, Sarrafiye, Bilezik/Ayar ve Döviz Kur Takip Sistemi prototipi.

---

## Teknoloji Yığını

- **Backend:** C# (.NET 8 Web API), SignalR (`/hubs/rates`), `IMemoryCache`, `BackgroundService` (`PeriodicTimer` + `SemaphoreSlim(1,1)`), Entity Framework Core + Npgsql (PostgreSQL)
- **Frontend:** React 18, Vite, Tailwind CSS (Açık/Beyaz Tema), Lucide Icons, Recharts, `@microsoft/signalr`

---

## Proje Klasör Yapısı

```text
kuyumcu/
├── backend/                  # .NET 8 Web API + SignalR + 3 sn Arka Plan Motoru
│   ├── Controllers/          # REST API (Rates, AdminMargins, DataSources)
│   ├── Data/                 # AppDbContext & Otomatik Seed (DbSeeder)
│   ├── Dtos/                 # API ve SignalR veri sözleşmeleri
│   ├── Hubs/                 # RatesHub (/hubs/rates)
│   ├── Models/               # PostgreSQL 5 tablo entity tanımları
│   ├── Services/             # Harem/Altınkaynak/Simülasyon sağlayıcıları, Devre Kesici, Hesaplama, Cache
│   └── appsettings.json      # PostgreSQL bağlantı cümlesi ve motor ayarları
├── frontend/                 # React + Vite + Tailwind + Recharts arayüzü
│   └── src/
│       ├── components/       # Navbar
│       ├── pages/            # Vitrin, Tüm Kurlar, Grafik & Geçmiş, Yönetim Paneli
│       ├── services/         # REST API & SignalR istemcisi
│       └── utils/            # TR formatlayıcılar
├── docker-compose.yml        # Hazır PostgreSQL 16 konteyneri
└── start-dev.ps1             # Tek komutla başlatma betiği (Windows)
```

---

## PostgreSQL Bağlantı Cümlesi (`backend/appsettings.json`)

```json
"ConnectionStrings": {
  "DefaultConnection": "Host=localhost;Port=5432;Database=kuyumcu_kur_db;Username=postgres;Password=postgres"
}
```

Uygulama ilk ayağa kalktığında `EnsureCreatedAsync` ile 5 tabloyu (`market_items`, `data_sources`, `margin_rules`, `current_rates`, `price_history`) otomatik oluşturur ve 4 kategoride 25 kalemi + son 30 güne ve son 24 saate ait gerçekçi geçmiş grafik verilerini otomatik seed eder.

---

## Gereksinimler

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Node.js 18+](https://nodejs.org/)
- PostgreSQL 15+ (veya Docker Desktop ile `docker compose up -d`)

---

## Tek Komutla Çalıştırma (Windows PowerShell)

```powershell
.\start-dev.ps1
```

### Manuel Adım Adım Çalıştırma

1. **PostgreSQL'i başlatın** (Docker kullanıyorsanız):
   ```powershell
   docker compose up -d
   ```
   *(Yerel PostgreSQL kullanıyorsanız `backend/appsettings.json` içindeki kullanıcı/şifre bilgisini kendi ortamınıza göre güncelleyin.)*

2. **Backend'i çalıştırın** (`http://localhost:5050`):
   ```powershell
   cd backend
   dotnet run
   ```

3. **Frontend'i çalıştırın** (`http://localhost:5173`):
   ```powershell
   cd frontend
   npm install
   npm run dev
   ```

Tarayıcıdan **`http://localhost:5173`** adresini açın.

---

## REST API & SignalR Uç Noktaları

| Metot / Tip | Adres | Açıklama |
|---|---|---|
| `WS / SignalR` | `/hubs/rates` | Gerçek zamanlı delta kur yayını (`ReceiveRateUpdates`) |
| `GET` | `/api/rates/live` | Ön muhasebe/satış için `IMemoryCache` üzerinden tüm canlı kurlar |
| `GET` | `/api/rates/{code}` | Tekil kalem canlı kuru (örn: `/api/rates/HAS`, `/api/rates/USD_TRY`) |
| `GET` | `/api/rates/{code}/history?range=1h\|24h\|7d\|30d` | Grafik verileri ve dönem özet istatistikleri |
| `GET / PUT` | `/api/admin/margins` | Kuyumcu marj, yuvarlama ve vitrin ayarları (anında SignalR yayını) |
| `GET / POST` | `/api/admin/sources` | Veri kaynağı sağlık durumu, devre kesici ve simülasyon kontrolü |
| `GET / POST` | `/api/bilsoft/status`, `/api/bilsoft/configure` | Bilsoft V4 API bağlantı durumu ve canlı firma oturumu yapılandırması |
| `GET / POST` | `/api/bilsoft/stocks`, `/api/bilsoft/invoices`, `/api/bilsoft/seed-demo` | Bilsoft stok/fatura listeleri ve tek tıkla kuyumcu demo veri yükleyici |
| `GET` | `/api/bilsoft/has-analysis` | Fark Modülü 1: Has Altın Bazlı Gerçek Kâr/Zarar Analizi |
| `POST` | `/api/bilsoft/pos/lock-rate`, `/api/bilsoft/pos/checkout` | Fark Modülü 2: 60 sn Kur Kilitli Tezgah POS, hurda milyem takas, Zararına Satış Engeli ve Bilsoft fatura kesimi |
| `Swagger UI` | `http://localhost:5050/swagger` | Geliştirme ortamı API dokümantasyonu |

---

## Öne Çıkan İş Kuralları

- **Devre Kesici (Circuit Breaker):** Birincil kaynak (`Harem Altın`) art arda 3 kez hata/timeout verirse 30 saniyeliğine pasife alınır ve ikincil kaynağa (`Altınkaynak`) geçilir. Dış siteler WAF/Cloudflare engeline takılırsa **Canlı Piyasa Simülasyonu** otomatik devreye girer (Yönetim Panelinden manuel açılıp kapatılabilir).
- **Anomali Filtresi:** `Alış <= 0`, `Satış <= 0` veya `Alış > Satış` kayıtları reddedilir; son 3 saniyede `%15`'ten fazla ani sıçrama olursa yedek kaynaktan teyit istenir, tutarsızsa önceki geçerli fiyat korunur.
- **Anlık Marj Yayını:** Yönetim Panelinde marj veya vitrin ayarı kaydedildiği anda `IMemoryCache` yenilenir ve 3 saniyelik döngüyü beklemeden tüm ekranlara SignalR ile anında yansıtılır.
