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
          <h1 className="text-2xl font-extrabold tracking-tight text-[#0F172A]">
            Detaylı Piyasa ve Tüm Kurlar
          </h1>
          <p className="text-sm text-[#475569] mt-0.5">
            Tüm altın, sarrafiye, bilezik/ayar ve döviz kurlarının alış, satış, makas ve gün içi istatistikleri.
          </p>
        </div>

        {/* Anlık Arama Kutusu */}
        <div className="relative w-full sm:w-80">
          <Search className="w-4 h-4 text-[#475569] absolute left-3.5 top-1/2 -translate-y-1/2 pointer-events-none" />
          <input
            type="text"
            value={searchQuery}
            onChange={(e) => setSearchQuery(e.target.value)}
            placeholder="Kalem adı veya kodu ara (örn: Çeyrek, USD)..."
            className="w-full pl-10 pr-9 py-2.5 bg-white border border-[#E2E8F0] rounded-xl text-sm text-[#0F172A] placeholder-[#94A3B8] focus:outline-none focus:ring-2 focus:ring-amber-500/30 focus:border-amber-500 shadow-sm transition"
          />
          {searchQuery && (
            <button
              type="button"
              onClick={() => setSearchQuery('')}
              className="absolute right-3 top-1/2 -translate-y-1/2 text-[#475569] hover:text-[#0F172A]"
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
                  ? 'bg-[#0F172A] text-white border-[#0F172A] shadow-sm'
                  : 'bg-white text-[#475569] border-[#E2E8F0] hover:text-[#0F172A] hover:border-slate-300'
              }`}
            >
              <span>{cat.label}</span>
              <span
                className={`text-xs px-1.5 py-0.5 rounded-md tabular-nums ${
                  isActive
                    ? 'bg-white/15 text-white'
                    : 'bg-[#F8FAFC] text-[#475569] border border-[#E2E8F0]'
                }`}
              >
                {categoryCounts[cat.key] || 0}
              </span>
            </button>
          );
        })}
      </div>

      {/* Kapsamlı Tablo */}
      <div className="bg-white rounded-2xl border border-[#E2E8F0] shadow-sm overflow-hidden">
        <div className="overflow-x-auto">
          <table className="w-full text-left border-collapse">
            <thead>
              <tr className="bg-[#F8FAFC] border-b border-[#E2E8F0] text-[11px] font-bold uppercase tracking-wider text-[#475569]">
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
            <tbody className="divide-y divide-[#E2E8F0] text-sm">
              {filteredRates.length === 0 ? (
                <tr>
                  <td colSpan={9} className="py-12 text-center text-[#475569]">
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
                      className={`hover:bg-[#F8FAFC] transition-colors ${rowFlashClass}`}
                    >
                      <td className="py-3.5 px-4">
                        <span className="inline-flex items-center px-2 py-0.5 rounded-md bg-[#F8FAFC] border border-[#E2E8F0] font-mono text-xs font-semibold text-[#475569]">
                          {rate.code}
                        </span>
                      </td>

                      <td className="py-3.5 px-4">
                        <div className="flex items-center gap-2">
                          <div>
                            <button
                              type="button"
                              onClick={() => onSelectForHistory?.(rate.code)}
                              className="font-bold text-[#0F172A] hover:text-amber-700 transition text-left flex items-center gap-1.5 group"
                              title="Grafik analizini aç"
                            >
                              <span>{rate.name}</span>
                              <LineChart className="w-3.5 h-3.5 text-[#94A3B8] opacity-0 group-hover:opacity-100 transition" />
                            </button>
                            <div className="text-[11px] text-[#475569]">
                              {CATEGORY_META[rate.category]?.label || rate.category}
                              {rate.isVitrin && (
                                <span className="ml-1.5 text-amber-700 font-semibold">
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
                            ? 'text-[#16A34A]'
                            : flash?.dir === 'DUSUS'
                            ? 'text-[#DC2626]'
                            : 'text-[#0F172A]'
                        }`}
                      >
                        {formatPrice(rate.finalBuy, rate.decimalPlaces)}
                        {unit && <span className="text-xs text-[#475569] ml-0.5">{unit}</span>}
                      </td>

                      <td
                        className={`py-3.5 px-4 text-right font-bold tabular-nums ${
                          flash?.dir === 'ARTIS'
                            ? 'text-[#16A34A]'
                            : flash?.dir === 'DUSUS'
                            ? 'text-[#DC2626]'
                            : 'text-[#0F172A]'
                        }`}
                      >
                        {formatPrice(rate.finalSell, rate.decimalPlaces)}
                        {unit && <span className="text-xs text-[#475569] ml-0.5">{unit}</span>}
                      </td>

                      <td className="py-3.5 px-4 text-right font-medium text-[#475569] tabular-nums">
                        {formatPrice(spread, rate.decimalPlaces)}
                        {unit && <span className="text-xs ml-0.5">{unit}</span>}
                      </td>

                      <td className="py-3.5 px-4 text-right text-[#475569] tabular-nums">
                        {formatPrice(rate.dailyLow, rate.decimalPlaces)}
                      </td>

                      <td className="py-3.5 px-4 text-right text-[#475569] tabular-nums">
                        {formatPrice(rate.dailyHigh, rate.decimalPlaces)}
                      </td>

                      <td className="py-3.5 px-4 text-right">
                        <span
                          className={`inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full text-xs font-bold tabular-nums border ${
                            isUp
                              ? 'bg-green-50 text-[#16A34A] border-green-200'
                              : isDown
                              ? 'bg-red-50 text-[#DC2626] border-red-200'
                              : 'bg-slate-50 text-[#475569] border-[#E2E8F0]'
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

                      <td className="py-3.5 px-4 text-right text-xs font-medium text-[#475569] tabular-nums">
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
