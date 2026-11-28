import React, { useEffect, useMemo, useState } from 'react';
import {
  Maximize2,
  Minimize2,
  ArrowUpRight,
  ArrowDownRight,
  Minus,
  LayoutGrid,
  List,
  Gem,
  Clock,
} from 'lucide-react';
import {
  formatPrice,
  formatPercent,
  formatClock,
  getCurrencyUnit,
  CATEGORY_META,
} from '../utils/formatters';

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
      ? 'bg-green-50 text-[#16A34A] border-green-200'
      : isDown
      ? 'bg-red-50 text-[#DC2626] border-red-200'
      : 'bg-slate-50 text-[#475569] border-[#E2E8F0]';

    const Icon = isUp ? ArrowUpRight : isDown ? ArrowDownRight : Minus;

    return (
      <span
        className={`inline-flex items-center gap-1 rounded-full border font-bold tabular-nums ${colorClass} ${
          large ? 'px-3 py-1 text-base' : 'px-2.5 py-0.5 text-sm'
        }`}
      >
        <Icon className={large ? 'w-4 h-4' : 'w-3.5 h-3.5'} />
        <span>{formatPercent(pct)}</span>
      </span>
    );
  };

  return (
    <div
      className={
        isFullscreenVitrin
          ? 'min-h-screen bg-[#F8FAFC] px-6 py-5 flex flex-col'
          : 'space-y-5'
      }
    >
      {/* Üst Başlık / TV Modu Çubuğu */}
      {isFullscreenVitrin ? (
        <div className="flex flex-wrap items-center justify-between gap-4 pb-5 mb-5 border-b border-[#E2E8F0]">
          <div className="flex items-center gap-3.5">
            <div className="w-12 h-12 rounded-2xl bg-amber-50 border border-amber-200 flex items-center justify-center shadow-sm">
              <Gem className="w-7 h-7 text-amber-600" />
            </div>
            <div>
              <h1 className="text-2xl sm:text-3xl font-extrabold tracking-tight text-[#0F172A]">
                ALTINKUR • CANLI VİTRİN KUR PANOSU
              </h1>
              <p className="text-sm text-[#475569] font-medium">
                Anlık Kuyumcu Alış ve Satış Fiyatları (3 Saniyede Bir Güncellenir)
              </p>
            </div>
          </div>

          <div className="flex items-center gap-3">
            <div className="flex items-center gap-2 px-3.5 py-2 rounded-xl bg-green-50 border border-green-200 text-[#16A34A] text-sm font-bold">
              <span className="w-2.5 h-2.5 rounded-full bg-[#16A34A] animate-pulse" />
              <span>{connectionState === 'connected' ? 'CANLI YAYIN' : 'BAĞLANIYOR'}</span>
            </div>

            <div className="flex items-center gap-2 px-4 py-2 rounded-xl bg-white border border-[#E2E8F0] text-lg font-extrabold text-[#0F172A] tabular-nums shadow-sm">
              <Clock className="w-5 h-5 text-amber-600" />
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
              className="inline-flex items-center gap-2 px-3.5 py-2 rounded-xl bg-white hover:bg-slate-50 border border-[#E2E8F0] text-sm font-semibold text-[#475569] hover:text-[#0F172A] shadow-sm transition"
              title="Tam Ekran Vitrin Modundan Çık (ESC)"
            >
              <Minimize2 className="w-4 h-4" />
              <span>Çıkış (ESC)</span>
            </button>
          </div>
        </div>
      ) : (
        <div className="flex flex-wrap items-center justify-between gap-4">
          <div>
            <h1 className="text-2xl font-extrabold tracking-tight text-[#0F172A]">
              Vitrin / TV Canlı Kur Panosu
            </h1>
            <p className="text-sm text-[#475569] mt-0.5">
              Mağaza ekranına yansıtılmak üzere seçilmiş{' '}
              <span className="font-semibold text-[#0F172A]">{vitrinRates.length}</span>{' '}
              vitrin kalemi anlık gösterilmektedir.
            </p>
          </div>

          <div className="flex items-center gap-2.5">
            {/* Kart / Geniş Satır Seçici */}
            <div className="flex items-center bg-white border border-[#E2E8F0] rounded-xl p-1 shadow-sm">
              <button
                type="button"
                onClick={() => setViewMode('cards')}
                className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold transition ${
                  viewMode === 'cards'
                    ? 'bg-[#F8FAFC] text-[#0F172A] border border-[#E2E8F0]'
                    : 'text-[#475569] hover:text-[#0F172A]'
                }`}
              >
                <LayoutGrid className="w-3.5 h-3.5" />
                <span>Kart</span>
              </button>
              <button
                type="button"
                onClick={() => setViewMode('rows')}
                className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-semibold transition ${
                  viewMode === 'rows'
                    ? 'bg-[#F8FAFC] text-[#0F172A] border border-[#E2E8F0]'
                    : 'text-[#475569] hover:text-[#0F172A]'
                }`}
              >
                <List className="w-3.5 h-3.5" />
                <span>TV Tablo</span>
              </button>
            </div>

            {/* Tam Ekran Vitrin Modu Butonu */}
            <button
              type="button"
              onClick={enterFullscreen}
              className="inline-flex items-center gap-2 px-4 py-2.5 rounded-xl bg-[#0F172A] hover:bg-slate-800 text-white text-sm font-semibold shadow-sm transition"
            >
              <Maximize2 className="w-4 h-4" />
              <span>Tam Ekran Vitrin Modu</span>
            </button>
          </div>
        </div>
      )}

      {/* Boş Durum */}
      {vitrinRates.length === 0 ? (
        <div className="bg-white border border-[#E2E8F0] rounded-2xl p-12 text-center">
          <p className="text-base font-semibold text-[#0F172A]">
            Vitrinde gösterilecek kalem bulunmuyor.
          </p>
          <p className="text-sm text-[#475569] mt-1">
            Yönetim Paneli üzerinden istediğiniz kalemlerin &ldquo;Vitrinde Göster&rdquo;
            seçeneğini aktif edebilirsiniz.
          </p>
        </div>
      ) : viewMode === 'cards' ? (
        /* KART DÜZENİ (Yüksek Okunabilirlikli Vitrin) */
        <div
          className={`grid gap-4 ${
            isFullscreenVitrin
              ? 'grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4 flex-1 content-start'
              : 'grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4'
          }`}
        >
          {vitrinRates.map((rate) => {
            const flash = flashMap[rate.code];
            const flashClass =
              flash?.dir === 'ARTIS'
                ? 'flash-row-up border-green-300'
                : flash?.dir === 'DUSUS'
                ? 'flash-row-down border-red-300'
                : 'border-[#E2E8F0]';
            const unit = getCurrencyUnit(rate.code);

            return (
              <div
                key={rate.code}
                className={`bg-white rounded-2xl border p-5 shadow-sm transition-colors duration-300 flex flex-col justify-between ${flashClass}`}
              >
                <div className="flex items-start justify-between gap-2 mb-4">
                  <div className="min-w-0">
                    <span className="inline-block text-[11px] font-semibold uppercase tracking-wider text-[#475569] mb-1">
                      {CATEGORY_META[rate.category]?.label || rate.category}
                    </span>
                    <h2
                      className={`font-extrabold text-[#0F172A] leading-tight truncate ${
                        isFullscreenVitrin ? 'text-2xl' : 'text-lg'
                      }`}
                    >
                      {rate.name}
                    </h2>
                  </div>
                  {renderDirectionBadge(rate, isFullscreenVitrin)}
                </div>

                <div className="grid grid-cols-2 gap-3 pt-3 border-t border-[#E2E8F0]">
                  <div className="bg-[#F8FAFC] rounded-xl p-3 border border-[#E2E8F0]/80">
                    <div className="text-xs font-semibold uppercase tracking-wider text-[#475569] mb-1">
                      ALIŞ
                    </div>
                    <div
                      className={`font-extrabold tabular-nums tracking-tight ${
                        flash?.dir === 'ARTIS'
                          ? 'text-[#16A34A]'
                          : flash?.dir === 'DUSUS'
                          ? 'text-[#DC2626]'
                          : 'text-[#0F172A]'
                      } ${isFullscreenVitrin ? 'text-3xl' : 'text-2xl'}`}
                    >
                      {formatPrice(rate.finalBuy, rate.decimalPlaces)}
                      {unit && (
                        <span className="text-sm font-bold text-[#475569] ml-0.5">
                          {unit}
                        </span>
                      )}
                    </div>
                  </div>

                  <div className="bg-[#F8FAFC] rounded-xl p-3 border border-[#E2E8F0]/80">
                    <div className="text-xs font-semibold uppercase tracking-wider text-[#475569] mb-1">
                      SATIŞ
                    </div>
                    <div
                      className={`font-extrabold tabular-nums tracking-tight ${
                        flash?.dir === 'ARTIS'
                          ? 'text-[#16A34A]'
                          : flash?.dir === 'DUSUS'
                          ? 'text-[#DC2626]'
                          : 'text-[#0F172A]'
                      } ${isFullscreenVitrin ? 'text-3xl' : 'text-2xl'}`}
                    >
                      {formatPrice(rate.finalSell, rate.decimalPlaces)}
                      {unit && (
                        <span className="text-sm font-bold text-[#475569] ml-0.5">
                          {unit}
                        </span>
                      )}
                    </div>
                  </div>
                </div>
              </div>
            );
          })}
        </div>
      ) : (
        /* GENİŞ SATIR TV TABLO DÜZENİ */
        <div className="bg-white rounded-2xl border border-[#E2E8F0] shadow-sm overflow-hidden">
          <div className="overflow-x-auto">
            <table className="w-full text-left border-collapse">
              <thead>
                <tr className="bg-[#F8FAFC] border-b border-[#E2E8F0] text-xs font-bold uppercase tracking-wider text-[#475569]">
                  <th className="py-4 px-6">Kalem Adı</th>
                  <th className="py-4 px-6 text-right">Alış</th>
                  <th className="py-4 px-6 text-right">Satış</th>
                  <th className="py-4 px-6 text-right">Değişim</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#E2E8F0]">
                {vitrinRates.map((rate) => {
                  const flash = flashMap[rate.code];
                  const rowFlashClass =
                    flash?.dir === 'ARTIS'
                      ? 'flash-row-up'
                      : flash?.dir === 'DUSUS'
                      ? 'flash-row-down'
                      : '';
                  const unit = getCurrencyUnit(rate.code);

                  return (
                    <tr
                      key={rate.code}
                      className={`hover:bg-[#F8FAFC]/80 transition-colors ${rowFlashClass}`}
                    >
                      <td className="py-4 px-6">
                        <div
                          className={`font-extrabold text-[#0F172A] ${
                            isFullscreenVitrin ? 'text-2xl' : 'text-lg'
                          }`}
                        >
                          {rate.name}
                        </div>
                        <div className="text-xs font-medium text-[#475569]">
                          {CATEGORY_META[rate.category]?.label || rate.category}
                        </div>
                      </td>
                      <td
                        className={`py-4 px-6 text-right font-extrabold tabular-nums ${
                          flash?.dir === 'ARTIS'
                            ? 'text-[#16A34A]'
                            : flash?.dir === 'DUSUS'
                            ? 'text-[#DC2626]'
                            : 'text-[#0F172A]'
                        } ${isFullscreenVitrin ? 'text-3xl' : 'text-2xl'}`}
                      >
                        {formatPrice(rate.finalBuy, rate.decimalPlaces)}
                        {unit && (
                          <span className="text-base font-semibold text-[#475569] ml-1">
                            {unit}
                          </span>
                        )}
                      </td>
                      <td
                        className={`py-4 px-6 text-right font-extrabold tabular-nums ${
                          flash?.dir === 'ARTIS'
                            ? 'text-[#16A34A]'
                            : flash?.dir === 'DUSUS'
                            ? 'text-[#DC2626]'
                            : 'text-[#0F172A]'
                        } ${isFullscreenVitrin ? 'text-3xl' : 'text-2xl'}`}
                      >
                        {formatPrice(rate.finalSell, rate.decimalPlaces)}
                        {unit && (
                          <span className="text-base font-semibold text-[#475569] ml-1">
                            {unit}
                          </span>
                        )}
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
        <div className="mt-auto pt-4 flex items-center justify-between text-xs font-medium text-[#475569] border-t border-[#E2E8F0]">
          <span>Fiyatlar bilgilendirme amaçlıdır ve anlık piyasa verilerine göre güncellenmektedir.</span>
          <span className="tabular-nums">Son Veri Akışı: {formatClock(lastUpdatedAt)}</span>
        </div>
      )}
    </div>
  );
}
