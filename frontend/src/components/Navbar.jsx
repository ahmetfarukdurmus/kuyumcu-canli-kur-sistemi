import React from 'react';
import {
  Tv,
  Table2,
  LineChart,
  SlidersHorizontal,
  Gem,
  Clock,
  Radio,
  WifiOff,
  RefreshCw,
  Scale,
  Calculator,
} from 'lucide-react';
import { formatClock } from '../utils/formatters';

const NAV_TABS = [
  { id: 'vitrin', label: 'Vitrin Panosu', icon: Tv },
  { id: 'market', label: 'Tüm Kurlar', icon: Table2 },
  { id: 'history', label: 'Grafik & Geçmiş', icon: LineChart },
  { id: 'has-balance', label: 'Has Kâr/Zarar', icon: Scale },
  { id: 'counter-pos', label: 'Tezgah POS', icon: Calculator },
  { id: 'admin', label: 'Yönetim Paneli', icon: SlidersHorizontal },
];

export default function Navbar({
  activeTab,
  onTabChange,
  connectionState,
  lastUpdatedAt,
  activeSourceName,
  isSimulationActive,
}) {
  const isConnected = connectionState === 'connected';
  const isReconnecting = connectionState === 'reconnecting' || connectionState === 'connecting';

  return (
    <header className="sticky top-0 z-40 bg-white border-b border-[#E2E8F0] shadow-[0_1px_2px_rgba(15,23,42,0.03)]">
      <div className="max-w-[1440px] mx-auto px-4 sm:px-6 lg:px-8">
        <div className="flex flex-wrap items-center justify-between gap-3 min-h-[68px] py-2">
          {/* Kurumsal Logo Alanı */}
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 rounded-xl bg-amber-50 border border-amber-200 flex items-center justify-center shadow-sm">
              <Gem className="w-5 h-5 text-amber-600" />
            </div>
            <div>
              <div className="flex items-center gap-2">
                <span className="text-lg font-extrabold tracking-tight text-[#0F172A]">
                  ALTINKUR
                </span>
                <span className="text-[11px] font-semibold px-2 py-0.5 rounded-full bg-amber-50 text-amber-700 border border-amber-200">
                  KUYUMCU PRO
                </span>
              </div>
              <p className="text-xs text-[#475569] leading-tight">
                Gerçek Zamanlı Altın &amp; Döviz Takip
              </p>
            </div>
          </div>

          {/* 4 Ekran Sekmesi */}
          <nav className="flex items-center gap-1 bg-[#F8FAFC] p-1 rounded-xl border border-[#E2E8F0] overflow-x-auto">
            {NAV_TABS.map((tab) => {
              const Icon = tab.icon;
              const isActive = activeTab === tab.id;
              return (
                <button
                  key={tab.id}
                  type="button"
                  onClick={() => onTabChange(tab.id)}
                  className={`flex items-center gap-2 px-3.5 py-2 rounded-lg text-sm font-semibold whitespace-nowrap transition-all ${
                    isActive
                      ? 'bg-white text-[#0F172A] shadow-sm border border-[#E2E8F0]'
                      : 'text-[#475569] hover:text-[#0F172A] hover:bg-white/60 border border-transparent'
                  }`}
                >
                  <Icon
                    className={`w-4 h-4 ${isActive ? 'text-amber-600' : 'text-[#475569]'}`}
                  />
                  <span>{tab.label}</span>
                </button>
              );
            })}
          </nav>

          {/* Canlı Bağlantı Durumu ve Son Güncelleme Saati */}
          <div className="flex items-center gap-3">
            {/* Canlı Bağlantı Göstergesi */}
            <div
              className={`flex items-center gap-2 px-3 py-1.5 rounded-full border text-xs font-semibold ${
                isConnected
                  ? 'bg-green-50 border-green-200 text-[#16A34A]'
                  : isReconnecting
                  ? 'bg-amber-50 border-amber-200 text-amber-700'
                  : 'bg-red-50 border-red-200 text-[#DC2626]'
              }`}
              title={`Aktif Veri Kaynağı: ${activeSourceName || 'Bekleniyor'}`}
            >
              {isConnected ? (
                <>
                  <span className="relative flex h-2.5 w-2.5">
                    <span className="animate-ping absolute inline-flex h-full w-full rounded-full bg-green-400 opacity-75" />
                    <span className="relative inline-flex rounded-full h-2.5 w-2.5 bg-[#16A34A]" />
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

            {/* Aktif Kaynak + Son Güncelleme Saati */}
            <div className="hidden xl:flex items-center gap-2 px-3 py-1.5 rounded-lg bg-[#F8FAFC] border border-[#E2E8F0] text-xs text-[#475569]">
              <Radio
                className={`w-3.5 h-3.5 ${
                  isSimulationActive ? 'text-amber-600' : 'text-[#16A34A]'
                }`}
              />
              <span className="font-medium text-[#0F172A] max-w-[155px] truncate">
                {activeSourceName || 'Başlatılıyor'}
              </span>
            </div>

            <div className="flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-[#F8FAFC] border border-[#E2E8F0] text-xs font-semibold text-[#0F172A] tabular-nums">
              <Clock className="w-3.5 h-3.5 text-[#475569]" />
              <span>{formatClock(lastUpdatedAt)}</span>
            </div>
          </div>
        </div>
      </div>
    </header>
  );
}
