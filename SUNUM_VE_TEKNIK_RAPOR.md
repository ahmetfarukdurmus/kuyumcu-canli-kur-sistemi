# AltınKur — Kuyumcu Canlı Kur Takip, Has Altın Analizi ve Bilsoft V4 Entegrasyon Sistemi
## Sunum Kılavuzu ve Teknik İnceleme Raporu

> **Proje Konumu:** `backend/` (.NET 8 Web API) + `frontend/` (React 18 + Vite + Tailwind CSS) + PostgreSQL 16  
> **Hedef Sektör:** Perakende ve Toptan Kuyumculuk (Vitrin / Tezgah / Ön Muhasebe)  
> **Güvenlik Notu:** Bu dokümanda hiçbir canlı API şifresi, Bearer token veya firma vergi numarası yer almaz; tüm hassas yapılandırmalar `dotnet user-secrets` ve Git dışı `appsettings.Local.json` üzerinden yönetilir.

---

## 1. Projenin Amacı ve Sektörel Farkı

### Klasik Ön Muhasebe Yazılımları (Bilsoft vb.) Kuyumculukta Neden Tek Başına Yetersizdir?

Klasik ticari ön muhasebe yazılımları (Bilsoft, Logo, Mikro vb.) **Türk Lirası (TL) bazlı sabit fiyatlı ticaret** mantığıyla çalışır. Bir market veya tekstil mağazası 100 ₺'ye aldığı ürünü 130 ₺'ye sattığında gerçek anlamda +30 ₺ kâr etmiştir. Ancak kuyumculukta sermaye TL değil, **Has Altın (0.995 saflıkta gram altın)** cinsindendir. Bu yapısal fark nedeniyle klasik ön muhasebe tek başına 4 kritik kör nokta doğurur:

1. **TL Kârı Yanılsaması (Enflasyon / Kur Erimesi):**  
   Kuyumcu 1 ay önce Has Altın `5.500 ₺` iken `100 gr` altın stoğunu `550.000 ₺`'ye alır. 1 ay sonra Has Altın `6.200 ₺`'ye çıktığında aynı altını `595.000 ₺`'ye satarsa klasik ön muhasebe ekranı **"+45.000 ₺ Kâr"** gösterir. Oysa kuyumcu elindeki `595.000 ₺` ile ancak `95,97 gr` altın yerine koyabilir — yani gerçek sermayesi **`-4,03 gr` Has Altın erimiştir**.
2. **Tezgah Pazarlığı Sırasında Kur Oynaklığı:**  
   Altın fiyatları saniyeler içinde değişir. Müşteriyle 2–3 dakika pazarlık yapılırken kurun yukarı hareket etmesi, satıcının farkında olmadan marjını kaybetmesine yol açar.
3. **Hurda Altın Bozumu (Takas) ve Milyem Karmaşası:**  
   Kuyumcu satışlarının büyük bölümü müşterinin getirdiği 22 ayar (`0.916`), 18 ayar (`0.750`) veya 14 ayar (`0.585`) hurda altınların takasıyla gerçekleşir. Klasik POS ekranları milyem dönüşümünü anlık alış kuruyla birleştirip tek faturaya yansıtamaz.
4. **Kredi Kartı POS Komisyonu Kaynaklı Gizli Zarar:**  
   Dar marjla (örn. %2–%3) satılan bir 22 ayar bilezikte %2,5–%5,5 banka POS komisyonu hesaba katılmadan iskonto yapıldığında işlem fiilen zararına sonuçlanır.

### Geliştirdiğimiz İki Fark Modülü Bu Problemleri Nasıl Çözer?

| Fark Modülü | Çözdüğü Sektörel Problem | Somut Çıktı |
|---|---|---|
| **Fark Modülü 1: Has Altın Bazlı Gerçek Kâr/Zarar Analizi** (`HasBalancePage.jsx`) | Klasik TL bilançosunun gizlediği altın sermaye erimesini görünür kılar. | Bilsoft V4'ten çekilen her alış/satış faturasını **işlem tarihindeki Has Altın kuruna** bölerek nominal TL kârı ile gerçek Has Altın (gram) sermaye değişimini yan yana kıyaslar; sermaye eriyorsa kırmızı uyarı banner'ı üretir. |
| **Fark Modülü 2: 60 Saniye Kur Kilitli Tezgah POS** (`CounterPosPage.jsx`) | Pazarlık anındaki kur oynaklığını, hurda milyem hesap hatasını ve POS komisyonu kaynaklı zararına satışı önler. | Canlı kuru sunucu tarafında **60 saniye kilitler**, çok satırlı hurda milyem takasını otomatik mahsup eder, POS komisyonu sonrası minimum marjın altına düşülürse **Zararına Satış Engeli** ile satışı bloklar ve onaylanan satışı tek tıkla **canlı Bilsoft V4 faturası** olarak işler. |

---

## 2. Sistem Mimarisi ve Teknoloji Yığını

### Teknoloji Yığını
- **Backend:** C# / .NET 8 Web API, SignalR (WebSockets), `IMemoryCache`, `BackgroundService` (`PeriodicTimer` + `SemaphoreSlim`), Entity Framework Core 8 + Npgsql
- **Veritabanı:** PostgreSQL 16 (`kuyumcu_kur_db`)
- **Frontend:** React 18, Vite 5, Tailwind CSS 3 (Yüksek okunabilirlikli Açık/Beyaz Tema), Lucide Icons, Recharts, `@microsoft/signalr`
- **Harici Canlı Entegrasyonlar:**
  - Canlı Piyasa Kur Sağlayıcıları: Harem Altın (#1), **Altınkaynak Statik JSON (#2 — Aktif)**, Truncgil Finans (#3), Canlı Piyasa Simülasyonu (#4 — Çevrimdışı Son Çare)
  - Ön Muhasebe ERP: **Bilsoft V4 REST API** (`https://apiv4.bilsoft.com`) — Bearer JWT

### Uçtan Uca Veri Akış Diyagramı (ASCII)

```text
  [ Dış Canlı Kur Kaynakları ]                           [ Bilsoft V4 ERP Bulut ]
  +--------------------------+                           +----------------------+
  | #1 Harem Altın (POST/GET)|                           | apiv4.bilsoft.com    |
  | #2 Altınkaynak (Gold+Kur)|  (HTTP 200 ~55 ms)        | /api/Auth/GirisYap   |
  | #3 Truncgil v4 JSON      |                           | /api/Stok/getall,add |
  | #4 Simülatör (Son Çare)  |                           | /api/Fatura/Add,...  |
  +------------+-------------+                           +----------+-----------+
               | (Her 3 sn, Circuit Breaker + Anomali Filtresi)     ^
               v                                                    | (Bearer JWT)
  +-----------------------------------------------------------------+-----------+
  |                    .NET 8 WEB API (http://localhost:5050)                   |
  |                                                                             |
  |  +----------------------------------+    +-------------------------------+  |
  |  | MarketRateBackgroundService      |    | BilsoftApiService             |  |
  |  | PeriodicTimer(3s) + SemaphoreSlim|    | - Token Cache + Auth Lock     |  |
  |  | RateCalculationService (Marj/Rnd)|    | - Has Kâr/Zarar Analizi       |  |
  |  +--------+------------------+------+    | - 60 sn POS Kur Kilidi        |  |
  |           |                  |           | - Zararına Satış Engeli       |  |
  |           v                  v           +---------------+---------------+  |
  |  +-----------------+  +---------------+                  |                  |
  |  | IMemoryCache    |  | RatesHub      |                  |                  |
  |  | (Anlık Kurlar & |  | /hubs/rates   |                  |                  |
  |  |  60 sn LockId)  |  | (Delta Push)  |                  |                  |
  |  +--------+--------+  +-------+-------+                  |                  |
  |           |                   |                          |                  |
  |           +-------------------+-----------+--------------+                  |
  |                                           | (EF Core + Npgsql)              |
  +-------------------------------------------+---------------------------------+
                                              |                 |
                +-----------------------------+                 | (REST + SignalR WS)
                v                                               v
  +-----------------------------+              +--------------------------------+
  | PostgreSQL 16 (5432)        |              | React 18 + Vite (localhost:5173|
  | - market_items (25 kalem)   |              | 1. Vitrin Panosu (Tam Ekran TV)|
  | - data_sources (4 kaynak)   |              | 2. Tüm Kurlar (Arama/Filtre)   |
  | - margin_rules              |              | 3. Grafik & Geçmiş (Recharts)  |
  | - current_rates             |              | 4. Has Kâr/Zarar (Bilsoft V4)  |
  | - price_history (60 sn/kayıt|              | 5. Tezgah POS (60 sn Kilit)    |
  | - bilsoft_stocks / invoices |              | 6. Yönetim Paneli (Marj/Sağlık)|
  +-----------------------------+              +--------------------------------+
```

---

## 3. Veritabanı Tabloları ve Entity İlişkileri

PostgreSQL (`kuyumcu_kur_db`) üzerinde [AppDbContext.cs](file:///c:/Users/ahmet/Desktop/kuyumcu/backend/Data/AppDbContext.cs) ile yönetilen **7 tablo** bulunur (5 çekirdek kur tablosu + 2 Bilsoft ayna/senkronizasyon tablosu):

### Tablo Özeti

| Tablo Adı | Entity Sınıfı | Görevi ve Temel Kolonları |
|---|---|---|
| `market_items` | `MarketItem` | 4 kategoride (`HAS_KURESEL`, `SARRAFIYE`, `BIL_AYAR`, `DOVIZ_PARITE`) 25 kur kalemi. `id`, `code` (UNIQUE), `name`, `category`, `decimal_places`, `is_vitrin`, `is_active`, `sort_order`. |
| `data_sources` | `DataSource` | Dış kur sağlayıcı tanımı ve sağlık takibi. `id`, `name`, `endpoint_url`, `priority`, `timeout_ms`, `fail_count`, `is_active`, `last_status`. |
| `margin_rules` | `MarginRule` | Kalem bazlı kuyumcu marj ve yuvarlama kuralları. `id`, `item_id` (UNIQUE FK), `margin_type` (`FIXED`/`PERCENT`), `buy_margin`, `sell_margin`, `round_step`. |
| `current_rates` | `CurrentRate` | Her kalemin son geçerli ham/marjlı kuru ve gün içi istatistikleri. `item_id` (PK & FK), `source_id` (FK), `raw_buy`, `raw_sell`, `final_buy`, `final_sell`, `open_price`, `daily_high`, `daily_low`, `change_pct`, `direction`, `updated_at`. |
| `price_history` | `PriceHistory` | Grafik ekranı ve Has Kâr/Zarar tarihsel kur eşlemesi için 60 saniyede bir kaydedilen zaman serisi. `id`, `item_id` (FK), `final_buy`, `final_sell`, `recorded_at`. Bileşik indeks: `(item_id, recorded_at)`. |
| `bilsoft_stocks` | `BilsoftStockRecord` | Bilsoft stok kartlarının yerel ayna / demo tablosu (`external_id`, `kod` UNIQUE, `ad`, `grup`, `a_fiyat`, `s_fiyat`, `milyem`, `gram_agirlik`, `synced_to_bilsoft`). |
| `bilsoft_invoices` | `BilsoftInvoiceRecord` | Bilsoft alış/satış ve tezgah faturalarının yerel ayna / Has kur kayıt tablosu (`external_id`, `evrak_no` UNIQUE, `fatura_turu`, `unvan`, `fat_tarih`, `gtoplam`, `maliyet`, `has_rate_at_date`, `synced_to_bilsoft`). |

### Entity İlişki Diyagramı (ER)

```text
  +----------------+         1 : 1         +-----------------+
  |  market_items  |<--------------------->|  margin_rules   |
  |  (PK: id)      |   (item_id UNIQUE)    |  (FK: item_id)  |
  +-------+--------+                       +-----------------+
          |
          +------------ 1 : 1 ------------>+-----------------+         N : 1         +----------------+
          |            (PK/FK: item_id)    |  current_rates  |---------------------->|  data_sources  |
          |                                |  (FK: source_id)|                       |  (PK: id)      |
          |                                +-----------------+                       +----------------+
          |
          +------------ 1 : N ------------>+-----------------+
                       (FK: item_id)       |  price_history  |
                                           |  IX(item_id,    |
                                           |     recorded_at)|
                                           +-----------------+

  [ Bilsoft Senkronizasyon / Ayna Tabloları ]
  +------------------+      +--------------------+
  | bilsoft_stocks   |      | bilsoft_invoices   |
  | (UNIQUE: kod)    |      | (UNIQUE: evrak_no) |
  +------------------+      +--------------------+
```

---

## 4. Backend Kritik Sınıflar ve Metodlar (Kod Anlatımı İçin)

### 4.1 Canlı Kur Motoru, Circuit Breaker ve SignalR Yayını

1. **3 Saniyelik Arka Plan Döngüsü ve Çakışma Koruması:**
   - **Dosya:** [MarketRateBackgroundService.cs](file:///c:/Users/ahmet/Desktop/kuyumcu/backend/Services/MarketRateBackgroundService.cs)
   - `ExecuteAsync` metodu `PeriodicTimer(TimeSpan.FromSeconds(3))` ile her 3 saniyede bir `TryExecuteCycleAsync` çağırır.
   - `TryExecuteCycleAsync` içinde `SemaphoreSlim(1, 1)` üzerinde `await _semaphore.WaitAsync(0, stoppingToken)` kullanılır. Önceki HTTP isteği veya veritabanı yazımı henüz bitmemişse yeni tur beklemeden atlanır; böylece thread birikmesi veya yarış durumu (race condition) oluşmaz.
2. **4 Katmanlı Sağlayıcı Zinciri ve Circuit Breaker (Devre Kesici):**
   - **Dosyalar:** [RateEngineState.cs](file:///c:/Users/ahmet/Desktop/kuyumcu/backend/Services/RateEngineState.cs), [HaremAltinProvider.cs](file:///c:/Users/ahmet/Desktop/kuyumcu/backend/Services/HaremAltinProvider.cs), [AltinKaynakProvider.cs](file:///c:/Users/ahmet/Desktop/kuyumcu/backend/Services/AltinKaynakProvider.cs), [TruncgilProvider.cs](file:///c:/Users/ahmet/Desktop/kuyumcu/backend/Services/TruncgilProvider.cs), [LiveSimulationProvider.cs](file:///c:/Users/ahmet/Desktop/kuyumcu/backend/Services/LiveSimulationProvider.cs)
   - `FetchFromSourcesWithCircuitBreakerAsync` kaynakları öncelik sırasına göre dener (`#1 Harem Altın` → `#2 Altınkaynak` → `#3 Truncgil Finans` → `#4 Simülasyon`).
   - Bir dış kaynak art arda **3 kez** (`CircuitBreakerFailureThreshold = 3`) hata veya timeout verirse `RateEngineState.TripCircuitBreaker(sourceId, 30)` tetiklenir ve o kaynak **30 saniye** boyunca `ConcurrentDictionary` tabanlı cooldown listesine alınır. Cooldown süresince o kaynağa hiç HTTP isteği atılmadan doğrudan sıradaki sağlıklı kaynağa (`Altınkaynak`, ortalama ~55 ms) geçilir.
   - `AltinKaynakProvider.FetchRatesAsync`, `/public/Gold` ve `/public/Currency` uçlarını `Task.WhenAll` ile paralel çeker; Türkçe sayı biçimini (`6.084`, `3.654,14`, `50,720`) `tr-TR` kültürüyle ayrıştırır.
3. **Veri Doğrulama, %15 Anomali Filtresi ve Kuyumcu Marjı:**
   - **Dosya:** [RateCalculationService.cs](file:///c:/Users/ahmet/Desktop/kuyumcu/backend/Services/RateCalculationService.cs)
   - `IsValidRawQuote`: `RawBuy <= 0`, `RawSell <= 0` veya `RawBuy > RawSell` olan bozuk kayıtları reddeder.
   - `IsAnomalousJump` & `IsConfirmedByBackup`: Önceki geçerli fiyata göre 3 saniye içinde **%15'ten fazla ani sıçrama** tespit edilirse yedek gerçek sağlayıcıdan (`FetchBackupConfirmationQuotesAsync`) teyit alınır; yedek kaynakla %5 tolerans içinde örtüşmüyorsa eski geçerli fiyat korunur.
   - `ApplyMarginRule`:
     - `FIXED` ise: `FinalBuy = RawBuy - BuyMargin`, `FinalSell = RawSell + SellMargin`
     - `PERCENT` ise: `FinalBuy = RawBuy * (1 - BuyMargin / 100)`, `FinalSell = RawSell * (1 + SellMargin / 100)`
     - Sonuçlar `RoundToStep(value, rule.RoundStep, decimalPlaces)` ile adım yuvarlamasına tabi tutulur.
4. **Önbellek, SignalR Delta Yayını ve Anlık Admin Güncellemesi:**
   - **Dosyalar:** [RateCacheService.cs](file:///c:/Users/ahmet/Desktop/kuyumcu/backend/Services/RateCacheService.cs), [RatesHub.cs](file:///c:/Users/ahmet/Desktop/kuyumcu/backend/Hubs/RatesHub.cs), [AdminMarginsController.cs](file:///c:/Users/ahmet/Desktop/kuyumcu/backend/Controllers/AdminMarginsController.cs)
   - `RateCacheService` tüm kurları `IMemoryCache` üzerinde `CacheItemPriority.NeverRemove` ile tutar; böylece `/api/rates/live` ve `/api/rates/{code}` istekleri veritabanına gitmeden milisaniyeler içinde yanıt verir.
   - Her 3 saniyede bir yalnızca fiyatı değişen kalemler (`changedDtos`) SignalR üzerinden `ReceiveRateUpdates` olayıyla yayınlanır (frontend yalnızca değişen satırları 1 saniyeliğine yeşil/kırmızı parlatır).
   - Yeni bağlanan istemciye `RatesHub.OnConnectedAsync` anında tam snapshot gönderir.
   - Yönetim Panelinden marj veya vitrin ayarı kaydedildiğinde `AdminMarginsController`, `RecalculateAndBroadcastForItemsAsync` metodunu çağırır; 3 saniyelik döngüyü beklemeden yeni fiyatlar anında tüm ekranlara basılır.
   - `MarketRateBackgroundService`, her **60 saniyede bir** aktif 25 kalemin anlık kapanışını `price_history` tablosuna toplu kaydeder.

---

### 4.2 `BilsoftApiService.cs` — Bearer Token Yaşam Döngüsü ve İlişkisel `Fatura/Add`

**Dosya:** [BilsoftApiService.cs](file:///c:/Users/ahmet/Desktop/kuyumcu/backend/Services/BilsoftApiService.cs)

#### A. İki Adımlı Bearer Token Alma (`TryEnsureTokenAsync`)
1. Eş zamanlı isteklerin birden fazla login atmasını önlemek için `SemaphoreSlim _authLock(1, 1)` ve bellek içi token önbelleği (`_cachedToken`, `_tokenExpiresAtUtc`) kullanılır; token süresinin dolmasına 2 dakika kala otomatik yenilenir.
2. **Adım 1 (`POST /api/Auth/GirisYapDonemGetir`):** `VeritabaniAd` boşsa firmanın VKN + kullanıcı adı/şifresi gönderilerek `data.firmaVeritabaniDTO[0].veritabaniAd` ve `firmaVeritabaniDonemDTO[0].donemYil` bilgileri otomatik keşfedilir (`TryExtractDonemInfo`).
3. **Adım 2 (`POST /api/Auth/GirisYap`):** `apiKullaniciAdi` + `apiKullaniciSifre` + firma bilgileri + `macAdresi` gönderilir; dönen JWT `data.token` ve `data.expiration` ayrıştırılır (`ExtractTokenFromLoginResponse`) ve sonraki tüm çağrılarda `Authorization: Bearer <token>` başlığına eklenir (`CreateAuthorizedClient`).

#### B. İlişkisel Nesne Çözümleme ve `POST /api/Fatura/Add`
Bilsoft V4, düz fatura başlığı yerine ilişkisel muhasebe bütünlüğünü tek işlemde ister (`CariKart ve CariIslem nesneleri dolu olması gerekmektedir!!`). Bu yüzden `PostInvoiceToLiveBilsoftAsync` çağrısından önce `ResolveLiveBilsoftContextAsync` paralel olarak (`Task.WhenAll`) canlı hesaptan 5 gerçek referansı çözer:

1. **Cari (`CariId`, `CariKod`):** `/api/CariKart/getall` taranır; `"Perakende Kuyum Müşterisi"` (`KYM-MUSTERI`) yoksa `/api/CariKart/add` ile otomatik oluşturulur.
2. **Stok (`StokId`):** `/api/Stok/getall` üzerinden seçilen veya `KYM-*` kodlu gerçek kuyum stok kartı (`id`, `kod`, `barkod`, `ad`, `birim`) eşlenir.
3. **Kasa (`KasaId`):** `/api/Kasalar/getall` içinden TL kasası (`dovizTurId == 2`, Merkez Kasa) seçilir.
4. **Depo (`DepoId`):** `/api/StokDepo/getall` üzerinden aktif depo ID'si alınır.
5. **Birim (`BirimId`, `BirimAd`):** `/api/StokBirim/getall` üzerinden birim eşlenir.

Ardından `POST /api/Fatura/Add` gövdesinde **5 ilişkisel alt nesne** birlikte gönderilir:
- `cariKart[]` → Müşteri kartı referansı
- `cariKart[0].cariIsl[]` → Cari borç/alacak hareketi (`tip: "4"`, `odendiMi: true`)
- `kasalarIsl` → Nakit kasa hareketi (Satışta `tip: "GİRİŞ"` / `tipId: 1`; Alışta `tip: "ÇIKIŞ"` / `tipId: 2`)
- `fatIsl[]` → Fatura ürün satırı (`stokId`, `depoId`, `miktar`, `brfiyat`, `gtopfiyat`, `kdvDahilId: 1`, `satisDovizTurId: 2`)
- `stokIsl[]` → Depo stok hareketi (Satışta `tur: "ÇIKIŞ"` / `tipId: 2`; Alışta `tur: "GİRİŞ"` / `tipId: 1`)

Canlı Bilsoft bağlantısı aktifken dönen yanıt hem HTTP durum kodu hem de `IsBilsoftFailureEnvelope` (`success: false`) açısından kontrol edilir; hata varsa sessizce yutulmaz, doğrudan kullanıcıya döndürülür.

---

### 4.3 Tezgah POS Matematiksel Mantığı (`lock-rate` ve `checkout`)

**Dosyalar:** [BilsoftController.cs](file:///c:/Users/ahmet/Desktop/kuyumcu/backend/Controllers/BilsoftController.cs) & [BilsoftApiService.cs](file:///c:/Users/ahmet/Desktop/kuyumcu/backend/Services/BilsoftApiService.cs)

#### 1. Sunucu Taraflı 60 Saniye Kur Kilidi (`CreatePosRateLockAsync`)
- `POST /api/bilsoft/pos/lock-rate` çağrıldığında `IMemoryCache` üzerinden o anki canlı `HAS`, `GRAM_ALTIN`, `AYAR_22`, `CEYREK_YENI` alış/satış fiyatları alınır.
- 12 karakterli benzersiz bir `LockId` üretilir, `ExpiresAtUtc = UtcNow + 60 sn` ile sunucu önbelleğine (`bilsoft_pos_lock_{LockId}`) kaydedilir.
- Satış onayı geldiğinde (`ExecutePosCheckoutAsync`), istemcinin gönderdiği fiyata güvenilmez; sunucu önbellekteki `LockId` kaydını okur. Süresi dolmuşsa (`UtcNow > ExpiresAtUtc + 3 sn` ağ toleransı) işlem reddedilir.

#### 2. Satılan Ürün, Hurda Milyem Bozumu ve POS Komisyonu Formülleri
Milyem katsayıları: **24 Ayar / Has = `0.995`**, **22 Ayar = `0.916`**, **18 Ayar = `0.750`**, **14 Ayar = `0.585`**, **8 Ayar = `0.333`**.

```text
1) Satılan Saf Has Gram       = Grams × PurityMilyem
2) Saf Altın Maliyeti (₺)     = Satılan Saf Has Gram × Kilitli Has Satış Kuru
3) Brüt Ürün Satış Fiyatı (₺) = max(0, Saf Altın Maliyeti + İşçilik − İskonto)

4) Hurda Saf Has Gram         = Σ (Hurda_i.Grams × Hurda_i.Milyem)
5) Hurda Takas Mahsubu (₺)    = Hurda Saf Has Gram × Kilitli Has Alış Kuru

6) Müşteriden Net Tahsilat(₺) = max(0, Brüt Ürün Satış Fiyatı − Hurda Takas Mahsubu)
7) POS Banka Komisyonu (₺)    = (Kart ise) Net Tahsilat × (PosCommissionPercent / 100)
```

#### 3. Zararına Satış Engeli (Loss Prevention Guard)
Kuyumcunun kasasına gerçekte giren net değer üzerinden hem frontend'de (anlık uyarı + buton kilidi) hem backend'de (HTTP 400 `BlockedByLossGuard = true`) çift katmanlı kontrol uygulanır:

```text
Efektif Net Gelir (₺)          = Brüt Ürün Satış Fiyatı − POS Banka Komisyonu
Minimum Güvenli Satış Tabanı   = Saf Altın Maliyeti × (1 + MinMarginPercent / 100)

EĞER Efektif Net Gelir < Minimum Güvenli Satış Tabanı İSE:
    → İşlem REDDEDİLİR (BlockedByLossGuard = true)
    → Eksik tutar (₺) ve taban fiyat satıcıya bildirilir.
DEĞİLSE:
    → Net İşlem Kârı (₺)       = Efektif Net Gelir − Saf Altın Maliyeti
    → Net İşlem Kârı (Has gr)  = Net İşlem Kârı (₺) / Kilitli Has Satış Kuru
    → Canlı Bilsoft V4 Satış Faturası (EvrakNo: TZG-yyyyMMdd-HHmmss) kesilir.
```

---

## 5. Canlı Demo Akışı (4 Dakikalık Sunum Senaryosu)

### Sunum Öncesi 30 Saniyelik Hazırlık Kontrolü
1. Yerel gizli bilgilerin `dotnet user-secrets list` (veya `backend/appsettings.Local.json`) içinde tanımlı olduğundan emin olun.
2. `powershell -ExecutionPolicy Bypass -File .\start-dev.ps1` ile PostgreSQL 16, Backend (`http://localhost:5050`) ve Frontend (`http://localhost:5173`) servislerini başlatın.
3. Tarayıcıda iki sekme hazır tutun: **`http://localhost:5173`** (AltınKur) ve **`app.bilsoft.com`** (Bilsoft Canlı Fatura & Stok Listesi).

### Dakika Dakika Sunum Akışı

| Süre | Sekme / Ekran | Ne Yapılacak & Jüriye Ne Vurgulanacak? |
|---|---|---|
| **00:00 – 00:45** | **1. Vitrin Panosu** + **2. Tüm Kurlar** | Sağ üstteki yeşil **"Canlı Bağlı • 3 sn"** göstergesini ve **Altınkaynak** canlı kaynağını gösterin. **"Tam Ekran Vitrin Modu"** butonuna basıp dükkan TV ekranı görünümünü gösterin, `ESC` ile çıkın. **Tüm Kurlar** sekmesinde kategori filtreleme (`Sarrafiye`, `Bilezik & Ayar`) ve anlık arama (`Çeyrek`) yapın; satırların yeşil/kırmızı flash efektine dikkat çekin. |
| **00:45 – 01:20** | **3. Grafik & Geçmiş** + **6. Yönetim Paneli** | Bir kaleme tıklayıp `24 Saat` / `30 Gün` Recharts alış-satış grafiğini ve 4 istatistik kartını gösterin. **Yönetim Paneli**ne geçip üstteki **Veri Kaynağı Sağlık / Circuit Breaker** kartlarını (Harem 30 sn devre kesici → Altınkaynak aktif → Truncgil yedek) gösterin. Bir kalemin satış marjını `+5 ₺` değiştirip **Kaydet**'e basın; 3 saniye beklemeden SignalR ile anında güncellendiğini vurgulayın. |
| **01:20 – 02:30** | **4. Has Kâr/Zarar** *(Fark Modülü 1)* | Üstteki **`Bilsoft V4 Canlı Bağlı`** rozetini gösterin. Varsayılan **`Sadece Kuyum İşlemleri`** filtresinin eski test faturalarını temizleyip yalnızca kuyumcu alış/satışlarını gösterdiğini, **Nominal TL Kârı** ile **Has Altın (gr) Sermaye Değişimi** kartlarını ve bar grafiği anlatın. *(İsteğe bağlı: `Bilsoft Stok Kartları` sekmesine geçip canlı `KYM-*` stoklarını gösterin.)* |
| **02:30 – 03:40** | **5. Tezgah POS** *(Fark Modülü 2)* | 1) Sağ üstten **"Kuru 60 sn Kilitle"** butonuna basın — geri sayım çubuğunun işlediğini gösterin.<br>2) `20 gr` **22 Ayar Bilezik** seçin, hurda satırına `5 gr` **22 Ayar (`0.916`)** girin (otomatik Has ve TL mahsubunu gösterin).<br>3) Ödeme tipini **Kart Taksitli POS (%5,5)** seçip iskontoyu artırarak kırmızı **"ZARARINA SATIŞ ENGELİ DEVREDE!"** uyarısının butonu kilitlediğini canlı kanıtlayın.<br>4) Ödemeyi **Nakit** yapıp iskontoyu düşürün ve **"Satışı Onayla ve Bilsoft'a İşle"** butonuna basın — `TZG-...` evrak numarası ve `+gr Has` kâr fişini gösterin. |
| **03:40 – 04:00** | **Bilsoft Canlı Doğrulama** | Fişteki **"Has Kâr/Zarar Ekranında Gör"** linkine tıklayın (yeni `TZG-...` faturasının tabloya eklendiğini gösterin), ardından yan sekmedeki **`app.bilsoft.com`** Fatura Listesi'ni yenileyip aynı faturanın gerçek Bilsoft ERP'ye düştüğünü göstererek sunumu bitirin. |

---

## 6. Muhtemel Teknik Sorular ve Cevapları (Jüri / Yönetici İçin 8 Kritik Soru)

### 1. "API şifreleri, firma VKN'si ve veritabanı şifresi kaynak kodda veya GitHub'da nasıl korunuyor?"
- **Cevap:** Takip edilen `appsettings.json` dosyasında tüm hassas alanlar boş (`""`) bırakılmıştır ve örnek şema için şifresiz `appsettings.example.json` sunulur. Gerçek kimlik bilgileri geliştirme ortamında repo dışındaki **`dotnet user-secrets`** deposunda (veya `.gitignore` ile engellenmiş `appsettings.Local.json` dosyasında), üretimde ise ortam değişkenlerinde (`EnvironmentVariables`) tutulur. `git log -p --all` ve `git fsck` ile geçmişte de sızıntı kalmadığı doğrulanmıştır.

### 2. "Her 3 saniyede bir veri çekerken dış API yavaşlarsa istekler üst üste binip sunucuyu kilitlemez mi?"
- **Cevap:** Hayır. `MarketRateBackgroundService` içinde `PeriodicTimer(3 sn)` yanında **`SemaphoreSlim(1, 1)`** ile `WaitAsync(0)` kilidi bulunur; önceki tur tamamlanmadan yeni tetikleme gelirse o tick temiz şekilde atlanır. Ayrıca her harici HTTP çağrısı `CancellationTokenSource.CancelAfter(TimeoutMs)` ile 2,5 saniye zaman aşımına sınırlandırılmıştır.

### 3. "Altınkaynak veya Harem Altın çökerse ya da hatalı (ör. 10 kat yanlış) fiyat dönerse vitrin ekranı bozulur mu?"
- **Cevap:** İki ayrı koruma katmanı vardır:
  1. **Circuit Breaker & Failover:** Bir kaynak art arda 3 kez hata/timeout verirse 30 saniye pasife alınır ve otomatik olarak sıradaki gerçek kaynağa (`Altınkaynak` → `Truncgil Finans`), internet tamamen kesilirse son çare yerel simülatöre geçilir.
  2. **Doğrulama & %15 Anomali Filtresi:** `Alış <= 0`, `Satış <= 0` veya `Alış > Satış` kayıtları reddedilir. 3 saniyede %15'ten fazla ani sıçrama olursa yedek gerçek kaynaktan teyit istenir; teyit edilmezse eski geçerli fiyat korunur.

### 4. "Yüzlerce ekran veya muhasebe modülü aynı anda kur çekerse PostgreSQL darboğaza girmez mi?"
- **Cevap:** Hayır. Tüm canlı okuma uçları (`GET /api/rates/live`, `GET /api/rates/{code}`) ve SignalR snapshot'ları veritabanına gitmeden doğrudan RAM üzerindeki **`IMemoryCache`**'ten hizmet verir. Ayrıca SignalR her 3 saniyede tüm tabloyu değil yalnızca fiyatı değişen kalemleri (**delta payload**) yayınlar; `price_history` ise 3 saniyede bir değil **60 saniyede bir** toplu yazılır.

### 5. "Tezgah POS'taki 60 saniyelik kur kilidi sadece tarayıcıda mı tutuluyor; kullanıcı sayfayı manipüle ederek eski fiyattan satış kesebilir mi?"
- **Cevap:** Hayır, kilit tamamen **sunucu taraflıdır**. `POST /api/bilsoft/pos/lock-rate` çağrısı benzersiz bir `LockId` üretip kilitli alış/satış kurlarını ve bitiş zamanını (`ExpiresAtUtc`) sunucudaki `IMemoryCache`'e yazar. `checkout` aşamasında istemcinin gönderdiği fiyat değil, sunucudaki `LockId` kaydının kurları kullanılır; süre dolmuşsa veya minimum marj ihlal edilmişse backend HTTP 400 ile işlemi reddeder.

### 6. "Bilsoft V4 entegrasyonunda karşılaştığınız en büyük teknik zorluk neydi ve nasıl çözdünüz?"
- **Cevap:** Bilsoft V4 `POST /api/Fatura/Add` ucu, sadece fatura başlığını kabul etmeyip ilişkisel bütünlük gereği tek payload içinde `cariKart`, `cariIsl`, `kasalarIsl`, `fatIsl` ve `stokIsl` alt nesnelerinin tamamının gerçek veritabanı ID'leriyle dolu olmasını istiyor. Bunu `ResolveLiveBilsoftContextAsync` ile çözdük: fatura kesilmeden önce canlı Bilsoft hesabındaki `CariKart` (yoksa otomatik oluşturarak), `Stok`, `Kasalar`, `StokDepo` ve `StokBirim` ID'leri paralel çekilip tam ilişkisel grafikle gönderiliyor.

### 7. "Has Altın Kâr/Zarar analizinde eski bir faturanın işlem tarihindeki Has Altın kuru nasıl bulunuyor?"
- **Cevap:** `BilsoftApiService.EnrichInvoicesWithHasRatesAsync`, her faturanın `fatTarih` değerine zaman olarak en yakın `HAS` kaydını PostgreSQL `price_history` zaman serisinden (indeksli `(item_id, recorded_at)` sorgusuyla) bulur. Fatura tutarı o tarihteki Has Altın kuruna bölünerek faturanın **Has Altın gram karşılığı** hesaplanır; alış ve satışların gram farkı bugünkü canlı Has kuruyla çarpılarak reel sermaye kazancı veya erimesi ortaya konur.

### 8. "Bu prototip birden fazla şubesi olan büyük bir kuyumculuk zincirine nasıl ölçeklenir?"
- **Cevap:** Mimari yatay ölçeklemeye hazırdır:
  - **SignalR:** Çoklu backend sunucusu için tek satırla Redis Backplane eklenebilir.
  - **PostgreSQL:** `price_history` tablosu aylık zaman bölümlendirmesine (table partitioning) uygundur.
  - **Çoklu Şube / Tenant:** `BilsoftOptions` yapısı şube (`SubeAd`), dönem (`DonemYil`) ve veritabanı (`VeritabaniAd`) bazlı dinamik yapılandırmayı zaten destekliyor; her şube kendi marj kuralları ve Bilsoft cari/kasa eşlemesiyle ayrıştırılabilir.
