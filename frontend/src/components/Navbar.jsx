import React, { useState } from 'react';
import {
  Tv,
  Table2,
  LineChart,
  SlidersHorizontal,
  Clock,
  Radio,
  WifiOff,
  RefreshCw,
  Scale,
  Calculator,
  Layers,
  LogOut,
  Menu,
  X,
  CheckCircle2,
} from 'lucide-react';
import { formatClock } from '../utils/formatters';

export const PAGE_META = {
  vitrin: {
    title: 'Vitrin Panosu',
    subtitle: 'Mağaza TV ve müşteri ekranı için anlık kur vitrini',
  },
  market: {
    title: 'Tüm Kurlar',
    subtitle: 'Altın, sarrafiye, bilezik/ayar ve döviz piyasası detaylı tablosu',
  },
  history: {
    title: 'Grafik & Geçmiş',
    subtitle: 'Tarihsel alış-satış hareketleri ve dönem istatistikleri',
  },
  'counter-pos': {
    title: 'Tezgah POS',
    subtitle: '60 saniye kur kilitli satış, bozum ve takas ekranı',
  },
  'has-balance': {
    title: 'Has Kâr/Zarar',
    subtitle: 'Bilsoft V5 faturalarında gram bazlı gerçek sermaye analizi',
  },
  'bilsoft-v5': {
    title: 'Stok, Rapor & Ayarlar',
    subtitle: 'Bilsoft V5 stok, barkod satış, gün sonu raporu, POS ayarları ve TCMB',
  },
  admin: {
    title: 'Yönetim Paneli',
    subtitle: 'Kuyumcu marj kuralları, vitrin görünürlüğü ve veri kaynakları',
  },
};

const NAV_GROUPS = [
  {
    title: 'PİYASA',
    items: [
      { id: 'vitrin', label: 'Vitrin Panosu', icon: Tv },
      { id: 'market', label: 'Tüm Kurlar', icon: Table2 },
      { id: 'history', label: 'Grafik & Geçmiş', icon: LineChart },
    ],
  },
  {
    title: 'KUYUM & POS',
    items: [
      { id: 'counter-pos', label: 'Tezgah POS', icon: Calculator },
      { id: 'has-balance', label: 'Has Kâr/Zarar', icon: Scale },
    ],
  },
  {
    title: 'YÖNETİM',
    items: [
      { id: 'bilsoft-v5', label: 'Stok, Rapor & Ayarlar', icon: Layers },
      { id: 'admin', label: 'Yönetim Paneli', icon: SlidersHorizontal },
    ],
  },
];

export default function Navbar({
  activeTab,
  onTabChange,
  connectionState,
  lastUpdatedAt,
  activeSourceName,
  isSimulationActive,
  v5AuthState,
  onLogout,
  children,
}) {
  const [mobileMenuOpen, setMobileMenuOpen] = useState(false);

  const isConnected = connectionState === 'connected';
  const isReconnecting = connectionState === 'reconnecting' || connectionState === 'connecting';
  const currentMeta = PAGE_META[activeTab] || PAGE_META.vitrin;
  const isV5Connected = Boolean(v5AuthState?.connected || v5AuthState?.isAuthenticated);

  const handleSelectTab = (tabId) => {
    onTabChange(tabId);
    setMobileMenuOpen(false);
  };

  const renderSidebarContent = () => (
    <div className="flex flex-col h-full bg-white border-r border-[#E4E4E7]">
      {/* Üst Logo Alanı */}
      <div className="px-5 pt-5 pb-4 border-b border-[#E4E4E7]">
        <div className="flex items-center justify-between gap-2">
          <button
            type="button"
            onClick={() => handleSelectTab('vitrin')}
            className="text-left focus:outline-none group"
            title="Bilsoft — Canlı Kur & Kuyumcu POS"
          >
            <img
              src="/bilsoft-logo.svg"
              alt="Bilsoft"
              className="h-6 w-auto max-w-[180px] object-contain select-none"
            />
            <div className="text-[11px] font-semibold text-[#616371] mt-2 tracking-wide">
              Canlı Kur &amp; Kuyumcu POS
            </div>
          </button>

          <button
            type="button"
            onClick={() => setMobileMenuOpen(false)}
            className="lg:hidden p-1.5 rounded-lg text-[#616371] hover:text-[#010109] hover:bg-[#F3F3F4]"
            aria-label="Menüyü kapat"
          >
            <X className="w-5 h-5" />
          </button>
        </div>
      </div>

      {/* Gruplanmış Menü */}
      <nav className="flex-1 overflow-y-auto px-3 py-4 space-y-5">
        {NAV_GROUPS.map((group) => (
          <div key={group.title}>
            <div className="px-3 mb-2 text-[10px] font-extrabold uppercase tracking-[0.12em] text-[#808392]">
              {group.title}
            </div>
            <div className="space-y-1">
              {group.items.map((item) => {
                const Icon = item.icon;
                const isActive = activeTab === item.id;
                return (
                  <button
                    key={item.id}
                    type="button"
                    onClick={() => handleSelectTab(item.id)}
                    className={`relative w-full flex items-center gap-3 px-3.5 py-2.5 rounded-xl text-[13.5px] font-semibold transition-all text-left ${
                      isActive
                        ? 'bg-[#E5F0FF] text-[#023E8A] font-bold shadow-[inset_0_0_0_1px_rgba(176,210,254,0.65)]'
                        : 'text-[#494D5F] hover:text-[#023E8A] hover:bg-[#F3F3F4]'
                    }`}
                  >
                    {isActive && (
                      <span
                        className="absolute left-0 top-1.5 bottom-1.5 w-[3px] rounded-r-full bg-[#F48220]"
                        aria-hidden="true"
                      />
                    )}
                    <Icon
                      className={`w-[18px] h-[18px] shrink-0 ${
                        isActive ? 'text-[#023E8A]' : 'text-[#616371]'
                      }`}
                    />
                    <span className="truncate">{item.label}</span>
                  </button>
                );
              })}
            </div>
          </div>
        ))}
      </nav>

      {/* Alt V5 Durum Kartı & Çıkış */}
      <div className="p-3.5 border-t border-[#E4E4E7] space-y-2.5 bg-[#F3F3F4]/45">
        <div className="rounded-xl bg-white border border-[#E4E4E7] px-3 py-2.5 shadow-[0_1px_2px_rgba(1,1,9,0.03)]">
          <div className="flex items-center justify-between gap-2">
            <span className="inline-flex items-center gap-1.5 text-xs font-bold text-[#116130]">
              <CheckCircle2 className="w-3.5 h-3.5 text-[#1EA853] shrink-0" />
              <span>{isV5Connected ? 'V5 Bağlı' : 'V5 Oturum'}</span>
            </span>
            {v5AuthState?.selectedBranchId && (
              <span className="text-[10px] font-bold px-2 py-0.5 rounded-full bg-[#E5F0FF] text-[#023E8A] tabular-nums">
                Şube #{v5AuthState.selectedBranchId}
              </span>
            )}
          </div>
          {v5AuthState?.selectedBranchName && (
            <div className="text-[11px] text-[#616371] truncate mt-1">
              {v5AuthState.selectedBranchName}
            </div>
          )}
        </div>

        {onLogout && (
          <button
            type="button"
            onClick={onLogout}
            className="w-full inline-flex items-center justify-center gap-2 px-3 py-2 rounded-xl bg-white hover:bg-[#F8D9DF] border border-[#E4E4E7] hover:border-[#E73A41]/35 text-xs font-bold text-[#B91228] transition"
            title="Bilsoft V5 oturumunu kapat"
          >
            <LogOut className="w-3.5 h-3.5" />
            <span>Çıkış Yap</span>
          </button>
        )}
      </div>
    </div>
  );

  return (
    <div className="min-h-screen bg-[#F3F3F4] text-[#010109] flex">
      {/* Masaüstü Sabit Sidebar (w-64) */}
      <aside className="hidden lg:flex lg:flex-col lg:w-64 lg:fixed lg:inset-y-0 lg:left-0 z-40">
        {renderSidebarContent()}
      </aside>

      {/* Mobil Drawer */}
      {mobileMenuOpen && (
        <div className="fixed inset-0 z-50 lg:hidden flex">
          <div
            className="fixed inset-0 bg-[#010109]/40 backdrop-blur-[1px]"
            onClick={() => setMobileMenuOpen(false)}
          />
          <div className="relative w-72 max-w-[85vw] h-full z-10 shadow-2xl">
            {renderSidebarContent()}
          </div>
        </div>
      )}

      {/* Sağ Ana İçerik Sütunu */}
      <div className="flex-1 flex flex-col min-w-0 lg:pl-64">
        {/* İnce Üst Başlık Çubuğu (Topbar, h-16) */}
        <header className="sticky top-0 z-30 h-16 bg-white/95 backdrop-blur-md border-b border-[#E4E4E7] px-4 sm:px-6 lg:px-8 flex items-center justify-between gap-4">
          <div className="flex items-center gap-3 min-w-0">
            <button
              type="button"
              onClick={() => setMobileMenuOpen(true)}
              className="lg:hidden p-2 -ml-1 rounded-xl text-[#494D5F] hover:text-[#023E8A] hover:bg-[#E5F0FF]"
              aria-label="Menüyü aç"
            >
              <Menu className="w-5 h-5" />
            </button>
            <div className="min-w-0">
              <div className="text-sm sm:text-base font-extrabold tracking-tight text-[#010109] truncate leading-tight">
                {currentMeta.title}
              </div>
              <div className="hidden sm:block text-xs text-[#616371] truncate">
                {currentMeta.subtitle}
              </div>
            </div>
          </div>

          {/* Sağ: Kesilmeden Tam Görünen Canlı Durum, Kaynak & Saat */}
          <div className="flex items-center gap-2.5 shrink-0">
            <div
              className={`inline-flex items-center gap-2 px-3 py-1.5 rounded-full border text-xs font-bold whitespace-nowrap ${
                isConnected
                  ? 'bg-[#ECFCF2] border-[#1EA853]/30 text-[#116130]'
                  : isReconnecting
                  ? 'bg-[#FFEFC7] border-[#FFA41B]/45 text-[#A95308]'
                  : 'bg-[#F8D9DF] border-[#E73A41]/30 text-[#B91228]'
              }`}
              title={`Aktif Veri Kaynağı: ${activeSourceName || 'Bekleniyor'}`}
            >
              {isConnected ? (
                <>
                  <span className="relative flex h-2 w-2">
                    <span className="animate-ping absolute inline-flex h-full w-full rounded-full bg-[#1EA853] opacity-75" />
                    <span className="relative inline-flex rounded-full h-2 w-2 bg-[#1EA853]" />
                  </span>
                  <span>Canlı Bağlı • 3 sn</span>
                </>
              ) : isReconnecting ? (
                <>
                  <RefreshCw className="w-3.5 h-3.5 animate-spin" />
                  <span>Bağlanıyor...</span>
                </>
              ) : (
                <>
                  <WifiOff className="w-3.5 h-3.5" />
                  <span>Bağlantı Kesildi</span>
                </>
              )}
            </div>

            <div className="hidden md:inline-flex items-center gap-2 px-3 py-1.5 rounded-full bg-[#F3F3F4] border border-[#E4E4E7] text-xs font-semibold text-[#28283A] whitespace-nowrap">
              <Radio
                className={`w-3.5 h-3.5 shrink-0 ${
                  isSimulationActive ? 'text-[#F48220]' : 'text-[#1EA853]'
                }`}
              />
              <span>{activeSourceName || 'Başlatılıyor'}</span>
            </div>

            <div className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-full bg-[#E5F0FF]/65 border border-[#B0D2FE]/70 text-xs font-extrabold text-[#023E8A] tabular-nums whitespace-nowrap">
              <Clock className="w-3.5 h-3.5 text-[#023E8A]" />
              <span>{formatClock(lastUpdatedAt)}</span>
            </div>
          </div>
        </header>

        {/* Sayfa İçeriği */}
        <main className="flex-1 w-full max-w-[1520px] mx-auto px-4 sm:px-6 lg:px-8 py-6">
          {children}
        </main>
      </div>
    </div>
  );
}
