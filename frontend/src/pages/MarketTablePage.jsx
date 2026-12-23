import React, { useMemo, useState } from 'react';
import {
  Search,
  X,
  ArrowUpRight,
  ArrowDownRight,
  Minus,
  LineChart,
} from 'lucide-react';
import {
  CATEGORY_LIST,
  CATEGORY_META,
  formatPrice,
  formatPercent,
  formatClock,
  getCurrencyUnit,
} from '../utils/formatters';

export default function MarketTablePage({ rates, flashMap, onSelectForHistory }) {
  const [selectedCategory, setSelectedCategory] = useState('ALL');
  const [searchQuery, setSearchQuery] = useState('');

  const categoryCounts = useMemo(() => {
    const counts = { ALL: rates.length };
    for (const r of rates) {
      counts[r.category] = (counts[r.category] || 0) + 1;
    }
    return counts;
  }, [rates]);

  const filteredRates = useMemo(() => {
    const query = searchQuery.trim().toLocaleLowerCase('tr-TR');
    return rates
      .filter((r) => {
        if (selectedCategory !== 'ALL' && r.category !== selectedCategory) {
          return false;
        }
        if (!query) return true;
        return (
          r.name.toLocaleLowerCase('tr-TR').includes(query) ||
          r.code.toLocaleLowerCase('tr-TR').includes(query)
        );
      })
      .sort((a, b) => (a.sortOrder ?? 0) - (b.sortOrder ?? 0));
  }, [rates, selectedCategory, searchQuery]);

  return (
    <div className="space-y-5">
      {/* Başlık ve Arama */}
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <h1 className="text-2xl font-extrabold tracking-tight text-[#010109]">
            Detaylı Piyasa ve Tüm Kurlar
          </h1>
          <p className="text-sm text-[#616371] mt-0.5">
            Tüm altın, sarrafiye, bilezik/ayar ve döviz kurlarının alış, satış, makas ve gün içi istatistikleri.
          </p>
        </div>

        {/* Anlık Arama Kutusu */}
        <div className="relative w-full sm:w-80">
          <Search className="w-4 h-4 text-[#616371] absolute left-3.5 top-1/2 -translate-y-1/2 pointer-events-none" />
          <input
            type="text"
            value={searchQuery}
            onChange={(e) => setSearchQuery(e.target.value)}
            placeholder="Kalem adı veya kodu ara (örn: Çeyrek, USD)..."
            className="w-full pl-10 pr-9 py-2.5 bg-white border border-[#E4E4E7] rounded-xl text-sm text-[#010109] placeholder-[#808392] focus:outline-none focus:ring-2 focus:ring-[#023E8A]/20 focus:border-[#023E8A] shadow-sm transition"
          />
          {searchQuery && (
            <button
              type="button"
              onClick={() => setSearchQuery('')}
              className="absolute right-3 top-1/2 -translate-y-1/2 text-[#616371] hover:text-[#010109]"
              aria-label="Aramayı temizle"
            >
              <X className="w-4 h-4" />
            </button>
          )}
        </div>
      </div>

      {/* Kategori Filtre Sekmeleri */}
      <div className="flex items-center gap-2 overflow-x-auto pb-1">
        {CATEGORY_LIST.map((cat) => {
          const isActive = selectedCategory === cat.key;
          return (
            <button
              key={cat.key}
              type="button"
              onClick={() => setSelectedCategory(cat.key)}
              className={`inline-flex items-center gap-2 px-4 py-2 rounded-xl text-sm font-semibold whitespace-nowrap border transition ${
                isActive
                  ? 'bg-[#023E8A] text-white border-[#023E8A] shadow-sm'
                  : 'bg-white text-[#494D5F] border-[#E4E4E7] hover:text-[#023E8A] hover:border-[#7CB4FD] hover:bg-[#E5F0FF]/40'
              }`}
            >
              <span>{cat.label}</span>
              <span
                className={`text-xs px-1.5 py-0.5 rounded-md tabular-nums ${
                  isActive
                    ? 'bg-white/20 text-white'
                    : 'bg-[#F3F3F4] text-[#616371] border border-[#E4E4E7]'
                }`}
              >
                {categoryCounts[cat.key] || 0}
              </span>
            </button>
          );
        })}
      </div>

      {/* Kapsamlı Tablo */}
      <div className="bs-card overflow-hidden">
        <div className="overflow-x-auto">
          <table className="w-full text-left border-collapse">
            <thead>
              <tr className="bg-[#E5F0FF]/45 border-b border-[#E4E4E7] text-[11px] font-bold uppercase tracking-wider text-[#023E8A]">
                <th className="py-3.5 px-4">Kalem Kodu</th>
                <th className="py-3.5 px-4">Kalem Adı</th>
                <th className="py-3.5 px-4 text-right">Alış Fiyatı</th>
                <th className="py-3.5 px-4 text-right">Satış Fiyatı</th>
                <th className="py-3.5 px-4 text-right">Makas Farkı</th>
                <th className="py-3.5 px-4 text-right">Gün İçi En Düşük</th>
                <th className="py-3.5 px-4 text-right">Gün İçi En Yüksek</th>
                <th className="py-3.5 px-4 text-right">Günlük Değişim (%)</th>
                <th className="py-3.5 px-4 text-right">Güncelleme</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[#E4E4E7] text-sm">
              {filteredRates.length === 0 ? (
                <tr>
                  <td colSpan={9} className="py-12 text-center text-[#616371]">
                    Arama kriterinize uygun kur kalemi bulunamadı.
                  </td>
                </tr>
              ) : (
                filteredRates.map((rate) => {
                  const flash = flashMap[rate.code];
                  const rowFlashClass =
                    flash?.dir === 'ARTIS'
                      ? 'flash-row-up'
                      : flash?.dir === 'DUSUS'
                      ? 'flash-row-down'
                      : '';
                  const unit = getCurrencyUnit(rate.code);
                  const spread = Math.max(0, Number(rate.finalSell) - Number(rate.finalBuy));
                  const pct = Number(rate.changePct ?? 0);
                  const isUp = pct > 0;
                  const isDown = pct < 0;

                  return (
                    <tr
                      key={rate.code}
                      className={`even:bg-[#F3F3F4]/35 hover:bg-[#E5F0FF]/30 transition-colors ${rowFlashClass}`}
                    >
                      <td className="py-3.5 px-4">
                        <span className="inline-flex items-center px-2 py-0.5 rounded-md bg-[#F3F3F4] border border-[#E4E4E7] font-mono text-xs font-semibold text-[#494D5F]">
                          {rate.code}
                        </span>
                      </td>

                      <td className="py-3.5 px-4">
                        <div className="flex items-center gap-2">
                          <div>
                            <button
                              type="button"
                              onClick={() => onSelectForHistory?.(rate.code)}
                              className="font-bold text-[#010109] hover:text-[#023E8A] transition text-left flex items-center gap-1.5 group"
                              title="Grafik analizini aç"
                            >
                              <span>{rate.name}</span>
                              <LineChart className="w-3.5 h-3.5 text-[#023E8A] opacity-0 group-hover:opacity-100 transition" />
                            </button>
                            <div className="text-[11px] text-[#616371]">
                              {CATEGORY_META[rate.category]?.label || rate.category}
                              {rate.isVitrin && (
                                <span className="ml-1.5 text-[#E16F0B] font-bold">
                                  • Vitrin
                                </span>
                              )}
                            </div>
                          </div>
                        </div>
                      </td>

                      <td
                        className={`py-3.5 px-4 text-right font-bold tabular-nums ${
                          flash?.dir === 'ARTIS'
                            ? 'text-[#178541]'
                            : flash?.dir === 'DUSUS'
                            ? 'text-[#B91228]'
                            : 'text-[#010109]'
                        }`}
                      >
                        {formatPrice(rate.finalBuy, rate.decimalPlaces)}
                        {unit && <span className="text-xs text-[#616371] ml-0.5">{unit}</span>}
                      </td>

                      <td
                        className={`py-3.5 px-4 text-right font-bold tabular-nums ${
                          flash?.dir === 'ARTIS'
                            ? 'text-[#178541]'
                            : flash?.dir === 'DUSUS'
                            ? 'text-[#B91228]'
                            : 'text-[#023E8A]'
                        }`}
                      >
                        {formatPrice(rate.finalSell, rate.decimalPlaces)}
                        {unit && <span className="text-xs text-[#616371] ml-0.5">{unit}</span>}
                      </td>

                      <td className="py-3.5 px-4 text-right font-medium text-[#616371] tabular-nums">
                        {formatPrice(spread, rate.decimalPlaces)}
                        {unit && <span className="text-xs ml-0.5">{unit}</span>}
                      </td>

                      <td className="py-3.5 px-4 text-right text-[#616371] tabular-nums">
                        {formatPrice(rate.dailyLow, rate.decimalPlaces)}
                      </td>

                      <td className="py-3.5 px-4 text-right text-[#616371] tabular-nums">
                        {formatPrice(rate.dailyHigh, rate.decimalPlaces)}
                      </td>

                      <td className="py-3.5 px-4 text-right">
                        <span
                          className={`inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full text-xs font-bold tabular-nums border ${
                            isUp
                              ? 'bg-[#ECFCF2] text-[#178541] border-[#1EA853]/30'
                              : isDown
                              ? 'bg-[#F8D9DF] text-[#B91228] border-[#E73A41]/30'
                              : 'bg-[#F3F3F4] text-[#616371] border-[#E4E4E7]'
                          }`}
                        >
                          {isUp ? (
                            <ArrowUpRight className="w-3.5 h-3.5" />
                          ) : isDown ? (
                            <ArrowDownRight className="w-3.5 h-3.5" />
                          ) : (
                            <Minus className="w-3 h-3" />
                          )}
                          <span>{formatPercent(pct)}</span>
                        </span>
                      </td>

                      <td className="py-3.5 px-4 text-right text-xs font-medium text-[#616371] tabular-nums">
                        {formatClock(rate.updatedAt)}
                      </td>
                    </tr>
                  );
                })
              )}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  );
}
