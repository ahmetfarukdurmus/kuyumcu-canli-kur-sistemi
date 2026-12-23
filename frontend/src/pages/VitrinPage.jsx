import React, { useEffect, useMemo, useState } from 'react';
import {
  Maximize2,
  Minimize2,
  ArrowUpRight,
  ArrowDownRight,
  Minus,
  LayoutGrid,
  List,
  Clock,
} from 'lucide-react';
import {
  formatPrice,
  formatPercent,
  formatClock,
  getCurrencyUnit,
  CATEGORY_META,
} from '../utils/formatters';

const HERO_CODES = ['HAS', 'GRAM_ALTIN', 'USD_TRY', 'EUR_TRY'];

function getCategoryAccent(category) {
  switch (category) {
    case 'HAS_KURESEL':
      return { bar: '#023E8A', badgeText: 'text-[#023E8A]', badgeBg: 'bg-[#E5F0FF]' };
    case 'SARRAFIYE':
    case 'BIL_AYAR':
      return { bar: '#F48220', badgeText: 'text-[#A95308]', badgeBg: 'bg-[#FFF4D8]' };
    case 'DOVIZ_PARITE':
      return { bar: '#007D8C', badgeText: 'text-[#007D8C]', badgeBg: 'bg-[#CBF1F3]/75' };
    default:
      return { bar: '#023E8A', badgeText: 'text-[#023E8A]', badgeBg: 'bg-[#E5F0FF]' };
  }
}

export default function VitrinPage({
  rates,
  flashMap,
  isFullscreenVitrin,
  onToggleFullscreenVitrin,
  connectionState,
  lastUpdatedAt,
}) {
  const [viewMode, setViewMode] = useState('cards'); // 'cards' | 'rows'
  const [liveClock, setLiveClock] = useState(() => new Date());

  const vitrinRates = useMemo(
    () =>
      rates
        .filter((r) => r.isVitrin)
        .sort((a, b) => (a.sortOrder ?? 0) - (b.sortOrder ?? 0)),
    [rates]
  );

  const heroItems = useMemo(() => {
    const byCode = new Map(rates.map((r) => [r.code, r]));
    const picked = HERO_CODES.map((c) => byCode.get(c)).filter(Boolean);
    if (picked.length >= 4) return picked.slice(0, 4);
    const seen = new Set(picked.map((p) => p.code));
    for (const r of vitrinRates) {
      if (!seen.has(r.code)) {
        picked.push(r);
        seen.add(r.code);
        if (picked.length === 4) break;
      }
    }
    return picked;
  }, [rates, vitrinRates]);

  // Live clock for Fullscreen TV Mode
  useEffect(() => {
    if (!isFullscreenVitrin) return undefined;
    const id = setInterval(() => setLiveClock(new Date()), 1000);
    return () => clearInterval(id);
  }, [isFullscreenVitrin]);

  // ESC key exits Fullscreen Vitrin Mode
  useEffect(() => {
    if (!isFullscreenVitrin) return undefined;

    const handleKeyDown = (e) => {
      if (e.key === 'Escape') {
        onToggleFullscreenVitrin(false);
      }
    };

    const handleFsChange = () => {
      if (!document.fullscreenElement && isFullscreenVitrin) {
        onToggleFullscreenVitrin(false);
      }
    };

    window.addEventListener('keydown', handleKeyDown);
    document.addEventListener('fullscreenchange', handleFsChange);
    return () => {
      window.removeEventListener('keydown', handleKeyDown);
      document.removeEventListener('fullscreenchange', handleFsChange);
    };
  }, [isFullscreenVitrin, onToggleFullscreenVitrin]);

  const enterFullscreen = async () => {
    onToggleFullscreenVitrin(true);
    try {
      if (!document.fullscreenElement && document.documentElement.requestFullscreen) {
        await document.documentElement.requestFullscreen();
      }
    } catch {
      // Fallback: layout-only fullscreen works even if browser blocks Fullscreen API
    }
  };

  const exitFullscreen = async () => {
    onToggleFullscreenVitrin(false);
    try {
      if (document.fullscreenElement && document.exitFullscreen) {
        await document.exitFullscreen();
      }
    } catch {
      // ignore
    }
  };

  const renderDirectionBadge = (rate, large = false) => {
    const pct = Number(rate.changePct ?? 0);
    const isUp = pct > 0 || (pct === 0 && rate.direction === 'ARTIS');
    const isDown = pct < 0 || (pct === 0 && rate.direction === 'DUSUS');

    const colorClass = isUp
      ? 'bg-[#ECFCF2] text-[#178541] border-[#1EA853]/30'
      : isDown
      ? 'bg-[#F8D9DF] text-[#B91228] border-[#E73A41]/30'
      : 'bg-[#F3F3F4] text-[#616371] border-[#E4E4E7]';

    const Icon = isUp ? ArrowUpRight : isDown ? ArrowDownRight : Minus;

    return (
      <span
        className={`inline-flex items-center gap-1 rounded-full border font-bold tabular-nums shrink-0 ${colorClass} ${
          large ? 'px-3 py-1 text-sm' : 'px-2 py-0.5 text-xs'
        }`}
      >
        <Icon className={large ? 'w-4 h-4' : 'w-3 h-3'} />
        <span>{formatPercent(pct)}</span>
      </span>
    );
  };

  return (
    <div
      className={
        isFullscreenVitrin
          ? 'min-h-screen bg-[#F3F3F4] px-6 py-5 flex flex-col'
          : 'space-y-6'
      }
    >
      {/* Üst Başlık / TV Modu veya Hero Öne Çıkan Piyasa Şeridi */}
      {isFullscreenVitrin ? (
        <div className="bg-bilsoft-gradient rounded-2xl px-6 py-4 mb-5 shadow-lg flex flex-wrap items-center justify-between gap-4 text-white">
          <div className="flex items-center gap-4">
            <div className="bg-white rounded-xl px-4 py-2 shadow-sm shrink-0">
              <img
                src="/bilsoft-logo.svg"
                alt="Bilsoft"
                className="h-7 w-auto object-contain select-none"
              />
            </div>
            <div>
              <h1 className="text-xl sm:text-2xl font-extrabold tracking-tight text-white">
                CANLI VİTRİN KUR PANOSU
              </h1>
              <p className="text-xs sm:text-sm text-[#E5F0FF] font-medium">
                Anlık Kuyumcu Alış ve Satış Fiyatları • 3 Saniyede Bir Güncellenir
              </p>
            </div>
          </div>

          <div className="flex items-center gap-3">
            <div className="flex items-center gap-2 px-3.5 py-2 rounded-xl bg-[#ECFCF2] border border-[#1EA853]/30 text-[#116130] text-sm font-bold shadow-sm">
              <span className="w-2.5 h-2.5 rounded-full bg-[#1EA853] animate-pulse" />
              <span>{connectionState === 'connected' ? 'CANLI YAYIN' : 'BAĞLANIYOR'}</span>
            </div>

            <div className="flex items-center gap-2 px-4 py-2 rounded-xl bg-white text-lg font-extrabold text-[#010109] tabular-nums shadow-sm">
              <Clock className="w-5 h-5 text-[#F48220]" />
              <span>
                {liveClock.toLocaleTimeString('tr-TR', {
                  hour: '2-digit',
                  minute: '2-digit',
                  second: '2-digit',
                })}
              </span>
            </div>

            <button
              type="button"
              onClick={exitFullscreen}
              className="inline-flex items-center gap-2 px-3.5 py-2 rounded-xl bg-white/15 hover:bg-white/25 border border-white/25 text-sm font-semibold text-white transition"
              title="Tam Ekran Vitrin Modundan Çık (ESC)"
            >
              <Minimize2 className="w-4 h-4" />
              <span>Çıkış (ESC)</span>
            </button>
          </div>
        </div>
      ) : (
        /* Bilsoft 2025 Mavi Gradient Hero Özet Şeridi */
        <section className="bg-bilsoft-gradient rounded-2xl p-5 sm:p-6 text-white shadow-[0_10px_28px_rgba(2,62,138,0.18)] space-y-5">
          <div className="flex flex-wrap items-center justify-between gap-4">
            <div>
              <h1 className="text-xl sm:text-2xl font-extrabold tracking-tight text-white">
                Vitrin / TV Canlı Kur Panosu
              </h1>
              <p className="text-xs sm:text-sm text-[#E5F0FF]/90 mt-1">
                Mağaza ekranı için seçili{' '}
                <span className="font-bold text-[#FFD583]">{vitrinRates.length}</span> vitrin
                kalemi anlık piyasa verileriyle canlı izleniyor.
              </p>
            </div>

            <div className="flex flex-wrap items-center gap-2.5">
              {/* Cam Efektli Kart / TV Tablo Toggle */}
              <div className="inline-flex items-center bg-white/12 backdrop-blur-md border border-white/20 rounded-xl p-1">
                <button
                  type="button"
                  onClick={() => setViewMode('cards')}
                  className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-bold transition ${
                    viewMode === 'cards'
                      ? 'bg-white text-[#023E8A] shadow-sm'
                      : 'text-[#E5F0FF] hover:text-white'
                  }`}
                >
                  <LayoutGrid className="w-3.5 h-3.5" />
                  <span>Kart</span>
                </button>
                <button
                  type="button"
                  onClick={() => setViewMode('rows')}
                  className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-bold transition ${
                    viewMode === 'rows'
                      ? 'bg-white text-[#023E8A] shadow-sm'
                      : 'text-[#E5F0FF] hover:text-white'
                  }`}
                >
                  <List className="w-3.5 h-3.5" />
                  <span>TV Tablo</span>
                </button>
              </div>

              {/* Turmeric Ana CTA: Tam Ekran Vitrin Modu */}
              <button
                type="button"
                onClick={enterFullscreen}
                className="inline-flex items-center gap-2 px-4 py-2.5 rounded-xl bg-[#F48220] hover:bg-[#E16F0B] text-white text-xs sm:text-sm font-extrabold shadow-[0_6px_16px_rgba(244,130,32,0.35)] transition"
              >
                <Maximize2 className="w-4 h-4" />
                <span>Tam Ekran Vitrin Modu</span>
              </button>
            </div>
          </div>

          {/* Öne Çıkan 4 Canlı Değer (Cam Efektli Mini Özet Kutuları) */}
          {heroItems.length > 0 && (
            <div className="grid grid-cols-2 lg:grid-cols-4 gap-3 pt-1">
              {heroItems.map((item) => {
                const unit = getCurrencyUnit(item.code);
                const pct = Number(item.changePct ?? 0);
                const isUp = pct > 0;
                const isDown = pct < 0;
                return (
                  <div
                    key={item.code}
                    className="rounded-xl bg-white/10 backdrop-blur-sm border border-white/18 px-4 py-3 flex flex-col justify-between gap-1.5"
                  >
                    <div className="flex items-center justify-between gap-2">
                      <span className="text-[11px] font-bold text-[#E5F0FF] truncate">
                        {item.name}
                      </span>
                      <span
                        className={`text-[11px] font-extrabold tabular-nums px-2 py-0.5 rounded-full ${
                          isUp
                            ? 'bg-[#ECFCF2]/20 text-[#ECFCF2]'
                            : isDown
                            ? 'bg-[#F8D9DF]/25 text-[#F8D9DF]'
                            : 'bg-white/15 text-[#E5F0FF]'
                        }`}
                      >
                        {formatPercent(pct)}
                      </span>
                    </div>
                    <div className="flex items-baseline justify-between gap-2 tabular-nums">
                      <span className="text-lg sm:text-xl font-extrabold text-white tracking-tight">
                        {formatPrice(item.finalSell, item.decimalPlaces)}
                        {unit && (
                          <span className="text-xs font-bold text-[#FFD583] ml-1">{unit}</span>
                        )}
                      </span>
                      <span className="text-[11px] font-medium text-[#E5F0FF]/80">
                        Alış {formatPrice(item.finalBuy, item.decimalPlaces)}
                      </span>
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </section>
      )}

      {/* Boş Durum */}
      {vitrinRates.length === 0 ? (
        <div className="bs-card p-12 text-center">
          <p className="text-base font-bold text-[#010109]">
            Vitrinde gösterilecek kalem bulunmuyor.
          </p>
          <p className="text-sm text-[#616371] mt-1">
            Yönetim Paneli üzerinden istediğiniz kalemlerin &ldquo;Vitrinde Göster&rdquo;
            seçeneğini aktif edebilirsiniz.
          </p>
        </div>
      ) : viewMode === 'cards' ? (
        /* 5x2 DENGELİ KART IZGARASI */
        <div
          className={`grid gap-4 grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-5 ${
            isFullscreenVitrin ? 'flex-1 content-start' : ''
          }`}
        >
          {vitrinRates.map((rate) => {
            const flash = flashMap[rate.code];
            const flashClass =
              flash?.dir === 'ARTIS'
                ? 'flash-row-up !border-[#1EA853]/60'
                : flash?.dir === 'DUSUS'
                ? 'flash-row-down !border-[#E73A41]/60'
                : '';
            const unit = getCurrencyUnit(rate.code);
            const spread = Math.max(0, Number(rate.finalSell) - Number(rate.finalBuy));
            const accent = getCategoryAccent(rate.category);

            return (
              <div
                key={rate.code}
                className={`bs-card-hover overflow-hidden flex flex-col justify-between ${flashClass}`}
              >
                {/* Üst 3px Kategori Vurgu Şeridi */}
                <div className="h-[3px] w-full" style={{ backgroundColor: accent.bar }} />

                <div className="p-4 flex-1 flex flex-col justify-between gap-3.5">
                  {/* Kategori & Kesilmeyen Ürün Adı */}
                  <div>
                    <span
                      className={`inline-block text-[10px] font-extrabold uppercase tracking-wider px-2 py-0.5 rounded-md ${accent.badgeBg} ${accent.badgeText}`}
                    >
                      {CATEGORY_META[rate.category]?.label || rate.category}
                    </span>
                    <h2
                      className={`font-extrabold text-[#010109] leading-snug mt-2 ${
                        isFullscreenVitrin ? 'text-xl' : 'text-[15px]'
                      }`}
                    >
                      {rate.name}
                    </h2>
                  </div>

                  {/* Alış (Nötr) & Satış (Öne Çıkarılmış Bilsoft Mavi) */}
                  <div className="space-y-2 tabular-nums">
                    <div className="flex items-baseline justify-between gap-2 px-3 py-2 rounded-xl bg-[#F3F3F4]/75 border border-[#E4E4E7]/80">
                      <span className="text-[11px] font-bold uppercase tracking-wider text-[#616371]">
                        Alış
                      </span>
                      <span
                        className={`font-extrabold tracking-tight ${
                          flash?.dir === 'ARTIS'
                            ? 'text-[#178541]'
                            : flash?.dir === 'DUSUS'
                            ? 'text-[#B91228]'
                            : 'text-[#1D1F2A]'
                        } ${isFullscreenVitrin ? 'text-2xl' : 'text-lg'}`}
                      >
                        {formatPrice(rate.finalBuy, rate.decimalPlaces)}
                        {unit && (
                          <span className="text-xs font-bold text-[#616371] ml-0.5">{unit}</span>
                        )}
                      </span>
                    </div>

                    <div className="flex items-baseline justify-between gap-2 px-3 py-2.5 rounded-xl bg-[#E5F0FF]/55 border border-[#B0D2FE]/70">
                      <span className="text-[11px] font-extrabold uppercase tracking-wider text-[#023E8A]">
                        Satış
                      </span>
                      <span
                        className={`font-black tracking-tight ${
                          flash?.dir === 'ARTIS'
                            ? 'text-[#178541]'
                            : flash?.dir === 'DUSUS'
                            ? 'text-[#B91228]'
                            : 'text-[#023E8A]'
                        } ${isFullscreenVitrin ? 'text-2xl' : 'text-xl'}`}
                      >
                        {formatPrice(rate.finalSell, rate.decimalPlaces)}
                        {unit && (
                          <span className="text-xs font-bold text-[#494D5F] ml-0.5">{unit}</span>
                        )}
                      </span>
                    </div>
                  </div>

                  {/* Alt Şerit: Alış-Satış Makası + Değişim Rozeti */}
                  <div className="pt-2.5 border-t border-[#E4E4E7] flex items-center justify-between gap-2">
                    <div className="text-[11px] font-semibold text-[#616371] tabular-nums">
                      Makas:{' '}
                      <span className="font-bold text-[#28283A]">
                        {formatPrice(spread, rate.decimalPlaces)}
                        {unit ? ` ${unit}` : ''}
                      </span>
                    </div>
                    {renderDirectionBadge(rate, isFullscreenVitrin)}
                  </div>
                </div>
              </div>
            );
          })}
        </div>
      ) : (
        /* GENİŞ SATIR TV TABLO DÜZENİ */
        <div className="bs-card overflow-hidden">
          <div className="overflow-x-auto">
            <table className="w-full text-left border-collapse">
              <thead>
                <tr className="bg-[#E5F0FF]/50 border-b border-[#E4E4E7] text-xs font-bold uppercase tracking-wider text-[#023E8A]">
                  <th className="py-4 px-6">Kalem Adı</th>
                  <th className="py-4 px-6 text-right">Alış</th>
                  <th className="py-4 px-6 text-right">Satış</th>
                  <th className="py-4 px-6 text-right">Makas</th>
                  <th className="py-4 px-6 text-right">Değişim</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#E4E4E7]">
                {vitrinRates.map((rate, idx) => {
                  const flash = flashMap[rate.code];
                  const rowFlashClass =
                    flash?.dir === 'ARTIS'
                      ? 'flash-row-up'
                      : flash?.dir === 'DUSUS'
                      ? 'flash-row-down'
                      : '';
                  const unit = getCurrencyUnit(rate.code);
                  const spread = Math.max(0, Number(rate.finalSell) - Number(rate.finalBuy));
                  const accent = getCategoryAccent(rate.category);

                  return (
                    <tr
                      key={rate.code}
                      className={`${idx % 2 === 1 ? 'bg-[#F3F3F4]/35' : 'bg-white'} hover:bg-[#E5F0FF]/30 transition-colors ${rowFlashClass}`}
                    >
                      <td className="py-4 px-6">
                        <div className="flex items-center gap-3">
                          <span
                            className="w-1 h-8 rounded-full shrink-0"
                            style={{ backgroundColor: accent.bar }}
                          />
                          <div>
                            <div
                              className={`font-extrabold text-[#010109] ${
                                isFullscreenVitrin ? 'text-2xl' : 'text-base'
                              }`}
                            >
                              {rate.name}
                            </div>
                            <div className="text-xs font-medium text-[#616371]">
                              {CATEGORY_META[rate.category]?.label || rate.category}
                            </div>
                          </div>
                        </div>
                      </td>
                      <td
                        className={`py-4 px-6 text-right font-extrabold tabular-nums ${
                          flash?.dir === 'ARTIS'
                            ? 'text-[#178541]'
                            : flash?.dir === 'DUSUS'
                            ? 'text-[#B91228]'
                            : 'text-[#1D1F2A]'
                        } ${isFullscreenVitrin ? 'text-3xl' : 'text-xl'}`}
                      >
                        {formatPrice(rate.finalBuy, rate.decimalPlaces)}
                        {unit && (
                          <span className="text-sm font-semibold text-[#616371] ml-1">
                            {unit}
                          </span>
                        )}
                      </td>
                      <td
                        className={`py-4 px-6 text-right font-black tabular-nums ${
                          flash?.dir === 'ARTIS'
                            ? 'text-[#178541]'
                            : flash?.dir === 'DUSUS'
                            ? 'text-[#B91228]'
                            : 'text-[#023E8A]'
                        } ${isFullscreenVitrin ? 'text-3xl' : 'text-xl'}`}
                      >
                        {formatPrice(rate.finalSell, rate.decimalPlaces)}
                        {unit && (
                          <span className="text-sm font-semibold text-[#616371] ml-1">
                            {unit}
                          </span>
                        )}
                      </td>
                      <td className="py-4 px-6 text-right text-sm font-semibold text-[#616371] tabular-nums">
                        {formatPrice(spread, rate.decimalPlaces)}
                        {unit && <span className="text-xs ml-0.5">{unit}</span>}
                      </td>
                      <td className="py-4 px-6 text-right">
                        {renderDirectionBadge(rate, true)}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {isFullscreenVitrin && (
        <div className="mt-auto pt-4 flex items-center justify-between text-xs font-medium text-[#616371] border-t border-[#E4E4E7]">
          <span>Fiyatlar bilgilendirme amaçlıdır ve anlık piyasa verilerine göre güncellenmektedir.</span>
          <span className="tabular-nums font-semibold text-[#28283A]">
            Son Veri Akışı: {formatClock(lastUpdatedAt)}
          </span>
        </div>
      )}
    </div>
  );
}
