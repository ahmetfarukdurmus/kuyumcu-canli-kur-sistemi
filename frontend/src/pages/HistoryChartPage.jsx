import React, { useEffect, useMemo, useState } from 'react';
import {
  ResponsiveContainer,
  AreaChart,
  Area,
  XAxis,
  YAxis,
  CartesianGrid,
  Tooltip,
  Legend,
} from 'recharts';
import {
  TrendingUp,
  TrendingDown,
  Activity,
  BarChart3,
  RefreshCw,
  ArrowUpRight,
  ArrowDownRight,
} from 'lucide-react';
import { api } from '../services/api';
import {
  CATEGORY_META,
  formatPrice,
  formatPercent,
  formatChartTimestamp,
  formatFullDateTime,
  getCurrencyUnit,
} from '../utils/formatters';

const TIME_RANGES = [
  { id: '1h', label: '1 Saat' },
  { id: '24h', label: '24 Saat' },
  { id: '7d', label: '7 Gün' },
  { id: '30d', label: '30 Gün' },
];

const QUICK_CODES = ['HAS', 'GRAM_ALTIN', 'CEYREK_YENI', 'AYAR_22', 'USD_TRY', 'EUR_TRY'];

function CustomTooltip({ active, payload, decimalPlaces, unit }) {
  if (!active || !payload || payload.length === 0) return null;
  const row = payload[0]?.payload;
  const buy = Number(row?.finalBuy ?? 0);
  const sell = Number(row?.finalSell ?? 0);
  const spread = Math.max(0, sell - buy);

  return (
    <div className="bg-white border border-[#E4E4E7] rounded-xl p-3.5 shadow-lg text-xs min-w-[200px]">
      <div className="font-bold text-[#010109] pb-2 mb-2 border-b border-[#E4E4E7]">
        {formatFullDateTime(row?.recordedAt)}
      </div>
      <div className="space-y-1.5 tabular-nums">
        <div className="flex items-center justify-between gap-4">
          <span className="flex items-center gap-1.5 text-[#616371] font-medium">
            <span className="w-2.5 h-2.5 rounded-full bg-[#1EA853]" />
            Satış Fiyatı
          </span>
          <span className="font-bold text-[#010109]">
            {formatPrice(sell, decimalPlaces)} {unit}
          </span>
        </div>
        <div className="flex items-center justify-between gap-4">
          <span className="flex items-center gap-1.5 text-[#616371] font-medium">
            <span className="w-2.5 h-2.5 rounded-full bg-[#023E8A]" />
            Alış Fiyatı
          </span>
          <span className="font-bold text-[#010109]">
            {formatPrice(buy, decimalPlaces)} {unit}
          </span>
        </div>
        <div className="flex items-center justify-between gap-4 pt-1.5 mt-1 border-t border-[#E4E4E7]">
          <span className="text-[#616371]">Makas Farkı</span>
          <span className="font-semibold text-[#494D5F]">
            {formatPrice(spread, decimalPlaces)} {unit}
          </span>
        </div>
      </div>
    </div>
  );
}

export default function HistoryChartPage({ rates, selectedCode, onSelectCode }) {
  const [range, setRange] = useState('24h');
  const [historyData, setHistoryData] = useState(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');

  const activeCode = selectedCode || rates[0]?.code || 'HAS';
  const liveItem = useMemo(
    () => rates.find((r) => r.code === activeCode) || null,
    [rates, activeCode]
  );

  const groupedItems = useMemo(() => {
    const groups = {};
    for (const r of rates) {
      if (!groups[r.category]) groups[r.category] = [];
      groups[r.category].push(r);
    }
    return groups;
  }, [rates]);

  const fetchHistory = async (code, selectedRange) => {
    if (!code) return;
    setLoading(true);
    setError('');
    try {
      const data = await api.getRateHistory(code, selectedRange);
      setHistoryData(data);
    } catch (err) {
      setError(err.message || 'Geçmiş veriler yüklenemedi.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    fetchHistory(activeCode, range);
  }, [activeCode, range]);

  const decimalPlaces = historyData?.decimalPlaces ?? liveItem?.decimalPlaces ?? 2;
  const unit = getCurrencyUnit(activeCode);

  const chartPoints = useMemo(() => {
    if (!historyData?.points) return [];
    return historyData.points.map((p) => ({
      ...p,
      finalBuy: Number(p.finalBuy),
      finalSell: Number(p.finalSell),
      label: formatChartTimestamp(p.recordedAt, range),
    }));
  }, [historyData, range]);

  const yDomain = useMemo(() => {
    if (chartPoints.length === 0) return ['auto', 'auto'];
    let min = Infinity;
    let max = -Infinity;
    for (const pt of chartPoints) {
      if (pt.finalBuy < min) min = pt.finalBuy;
      if (pt.finalSell > max) max = pt.finalSell;
    }
    const pad = Math.max((max - min) * 0.12, max * 0.0015);
    return [Math.max(0, min - pad), max + pad];
  }, [chartPoints]);

  const summary = historyData?.summary || {};
  const changePct = Number(summary.changePercent ?? 0);
  const isPositive = changePct >= 0;

  return (
    <div className="space-y-5">
      {/* Üst Başlık ve Zaman Aralığı */}
      <div className="flex flex-wrap items-end justify-between gap-4">
        <div>
          <h1 className="text-2xl font-extrabold tracking-tight text-[#010109]">
            Kur Geçmişi ve Grafik Analiz
          </h1>
          <p className="text-sm text-[#616371] mt-0.5">
            Seçili kalemin tarihsel alış ve satış fiyat hareketleri ile dönem istatistikleri.
          </p>
        </div>

        {/* Zaman Aralığı Butonları */}
        <div className="flex items-center gap-1.5 bg-white p-1 rounded-xl border border-[#E4E4E7] shadow-sm">
          {TIME_RANGES.map((tr) => {
            const active = range === tr.id;
            return (
              <button
                key={tr.id}
                type="button"
                onClick={() => setRange(tr.id)}
                className={`px-3.5 py-2 rounded-lg text-xs font-bold transition ${
                  active
                    ? 'bg-[#023E8A] text-white shadow-sm'
                    : 'text-[#616371] hover:text-[#023E8A] hover:bg-[#E5F0FF]/50'
                }`}
              >
                {tr.label}
              </button>
            );
          })}
        </div>
      </div>

      {/* Kalem Seçici & Hızlı Kısayollar */}
      <div className="bs-card p-4 flex flex-wrap items-center justify-between gap-4">
        <div className="flex flex-wrap items-center gap-3">
          <div className="min-w-[260px]">
            <label
              htmlFor="history-item-select"
              className="block text-[11px] font-bold uppercase tracking-wider text-[#616371] mb-1"
            >
              Kalem Seçimi
            </label>
            <select
              id="history-item-select"
              value={activeCode}
              onChange={(e) => onSelectCode(e.target.value)}
              className="w-full px-3.5 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-sm font-bold text-[#010109] focus:outline-none focus:ring-2 focus:ring-[#023E8A]/20 focus:border-[#023E8A]"
            >
              {Object.entries(groupedItems).map(([category, items]) => (
                <optgroup
                  key={category}
                  label={CATEGORY_META[category]?.label || category}
                >
                  {items.map((item) => (
                    <option key={item.code} value={item.code}>
                      {item.name} ({item.code})
                    </option>
                  ))}
                </optgroup>
              ))}
            </select>
          </div>

          <div className="flex flex-wrap items-center gap-1.5 pt-4">
            {QUICK_CODES.map((code) => {
              const found = rates.find((r) => r.code === code);
              if (!found) return null;
              const isSelected = activeCode === code;
              return (
                <button
                  key={code}
                  type="button"
                  onClick={() => onSelectCode(code)}
                  className={`px-3 py-1.5 rounded-lg text-xs font-semibold border transition ${
                    isSelected
                      ? 'bg-[#E5F0FF] border-[#7CB4FD] text-[#023E8A]'
                      : 'bg-[#F3F3F4] border-[#E4E4E7] text-[#494D5F] hover:text-[#023E8A] hover:bg-white'
                  }`}
                >
                  {found.name.replace(' (0.995)', '').replace(' (Yeni)', '').replace(' (Gram)', '')}
                </button>
              );
            })}
          </div>
        </div>

        {/* Seçili Kalem Anlık Fiyat Özeti */}
        {liveItem && (
          <div className="flex items-center gap-5 bg-[#F3F3F4] px-4 py-2.5 rounded-xl border border-[#E4E4E7] tabular-nums">
            <div>
              <div className="text-[11px] font-semibold text-[#616371]">Anlık Alış</div>
              <div className="text-lg font-extrabold text-[#010109]">
                {formatPrice(liveItem.finalBuy, liveItem.decimalPlaces)} {unit}
              </div>
            </div>
            <div className="h-8 w-px bg-[#E4E4E7]" />
            <div>
              <div className="text-[11px] font-semibold text-[#616371]">Anlık Satış</div>
              <div className="text-lg font-extrabold text-[#178541]">
                {formatPrice(liveItem.finalSell, liveItem.decimalPlaces)} {unit}
              </div>
            </div>
            <button
              type="button"
              onClick={() => fetchHistory(activeCode, range)}
              className="p-2 rounded-lg bg-white border border-[#E4E4E7] text-[#616371] hover:text-[#023E8A] transition"
              title="Grafiği yenile"
            >
              <RefreshCw className={`w-4 h-4 ${loading ? 'animate-spin' : ''}`} />
            </button>
          </div>
        )}
      </div>

      {/* Ana Grafik Kartı */}
      <div className="bs-card p-5">
        <div className="flex flex-wrap items-center justify-between gap-2 mb-4">
          <div>
            <h2 className="text-base font-extrabold text-[#010109]">
              {historyData?.name || liveItem?.name || activeCode} — Alış &amp; Satış Fiyat Hareketi
            </h2>
            <p className="text-xs text-[#616371]">
              Son {TIME_RANGES.find((t) => t.id === range)?.label} ({chartPoints.length} veri noktası)
            </p>
          </div>
        </div>

        {error && (
          <div className="mb-4 p-3 rounded-xl bg-[#F8D9DF] border border-[#E73A41]/30 text-sm text-[#B91228] font-medium">
            {error}
          </div>
        )}

        <div className="h-[380px] w-full">
          {loading && chartPoints.length === 0 ? (
            <div className="h-full flex items-center justify-center text-sm text-[#616371]">
              <RefreshCw className="w-5 h-5 animate-spin mr-2 text-[#023E8A]" />
              Grafik verileri yükleniyor...
            </div>
          ) : chartPoints.length === 0 ? (
            <div className="h-full flex items-center justify-center text-sm text-[#616371]">
              Bu zaman aralığında henüz kayıt bulunmuyor.
            </div>
          ) : (
            <ResponsiveContainer width="100%" height="100%">
              <AreaChart
                data={chartPoints}
                margin={{ top: 10, right: 20, left: 10, bottom: 5 }}
              >
                <defs>
                  <linearGradient id="sellFill" x1="0" y1="0" x2="0" y2="1">
                    <stop offset="5%" stopColor="#1EA853" stopOpacity={0.18} />
                    <stop offset="95%" stopColor="#1EA853" stopOpacity={0.01} />
                  </linearGradient>
                  <linearGradient id="buyFill" x1="0" y1="0" x2="0" y2="1">
                    <stop offset="5%" stopColor="#023E8A" stopOpacity={0.16} />
                    <stop offset="95%" stopColor="#023E8A" stopOpacity={0.01} />
                  </linearGradient>
                </defs>
                <CartesianGrid strokeDasharray="3 3" stroke="#E4E4E7" vertical={false} />
                <XAxis
                  dataKey="label"
                  tick={{ fill: '#616371', fontSize: 11 }}
                  tickLine={false}
                  axisLine={{ stroke: '#E4E4E7' }}
                  minTickGap={35}
                />
                <YAxis
                  domain={yDomain}
                  tick={{ fill: '#616371', fontSize: 11 }}
                  tickLine={false}
                  axisLine={false}
                  width={78}
                  tickFormatter={(val) => formatPrice(val, decimalPlaces)}
                />
                <Tooltip
                  content={
                    <CustomTooltip decimalPlaces={decimalPlaces} unit={unit} />
                  }
                />
                <Legend
                  verticalAlign="top"
                  height={32}
                  iconType="circle"
                  wrapperStyle={{ fontSize: '12px', fontWeight: 600 }}
                />
                <Area
                  type="monotone"
                  dataKey="finalSell"
                  name="Satış Fiyatı"
                  stroke="#1EA853"
                  strokeWidth={2.5}
                  fill="url(#sellFill)"
                  dot={false}
                  activeDot={{ r: 5, fill: '#1EA853', stroke: '#FFFFFF', strokeWidth: 2 }}
                  isAnimationActive={false}
                />
                <Area
                  type="monotone"
                  dataKey="finalBuy"
                  name="Alış Fiyatı"
                  stroke="#023E8A"
                  strokeWidth={2}
                  fill="url(#buyFill)"
                  dot={false}
                  activeDot={{ r: 5, fill: '#023E8A', stroke: '#FFFFFF', strokeWidth: 2 }}
                  isAnimationActive={false}
                />
              </AreaChart>
            </ResponsiveContainer>
          )}
        </div>
      </div>

      {/* Özet İstatistik Kartları (4 Kart) */}
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        <div className="bs-card-hover p-5">
          <div className="flex items-center justify-between mb-2">
            <span className="text-xs font-bold uppercase tracking-wider text-[#616371]">
              Dönem En Yüksek
            </span>
            <div className="w-8 h-8 rounded-lg bg-[#ECFCF2] border border-[#1EA853]/30 flex items-center justify-center">
              <TrendingUp className="w-4 h-4 text-[#178541]" />
            </div>
          </div>
          <div className="text-2xl font-extrabold text-[#010109] tabular-nums">
            {formatPrice(summary.periodHigh, decimalPlaces)}
            {unit && <span className="text-sm font-bold text-[#616371] ml-1">{unit}</span>}
          </div>
          <p className="text-xs text-[#616371] mt-1">Seçili aralıktaki en yüksek satış</p>
        </div>

        <div className="bs-card-hover p-5">
          <div className="flex items-center justify-between mb-2">
            <span className="text-xs font-bold uppercase tracking-wider text-[#616371]">
              Dönem En Düşük
            </span>
            <div className="w-8 h-8 rounded-lg bg-[#F8D9DF] border border-[#E73A41]/30 flex items-center justify-center">
              <TrendingDown className="w-4 h-4 text-[#B91228]" />
            </div>
          </div>
          <div className="text-2xl font-extrabold text-[#010109] tabular-nums">
            {formatPrice(summary.periodLow, decimalPlaces)}
            {unit && <span className="text-sm font-bold text-[#616371] ml-1">{unit}</span>}
          </div>
          <p className="text-xs text-[#616371] mt-1">Seçili aralıktaki en düşük alış</p>
        </div>

        <div className="bs-card-hover p-5">
          <div className="flex items-center justify-between mb-2">
            <span className="text-xs font-bold uppercase tracking-wider text-[#616371]">
              Dönem Ortalaması
            </span>
            <div className="w-8 h-8 rounded-lg bg-[#CBF1F3] border border-[#007D8C]/25 flex items-center justify-center">
              <BarChart3 className="w-4 h-4 text-[#007D8C]" />
            </div>
          </div>
          <div className="text-2xl font-extrabold text-[#010109] tabular-nums">
            {formatPrice(summary.averageSell, decimalPlaces)}
            {unit && <span className="text-sm font-bold text-[#616371] ml-1">{unit}</span>}
          </div>
          <p className="text-xs text-[#616371] mt-1 tabular-nums">
            Ort. Alış: {formatPrice(summary.averageBuy, decimalPlaces)} {unit}
          </p>
        </div>

        <div className="bs-card-hover p-5">
          <div className="flex items-center justify-between mb-2">
            <span className="text-xs font-bold uppercase tracking-wider text-[#616371]">
              Değişim Oranı
            </span>
            <div
              className={`w-8 h-8 rounded-lg border flex items-center justify-center ${
                isPositive
                  ? 'bg-[#ECFCF2] border-[#1EA853]/30'
                  : 'bg-[#F8D9DF] border-[#E73A41]/30'
              }`}
            >
              <Activity
                className={`w-4 h-4 ${isPositive ? 'text-[#178541]' : 'text-[#B91228]'}`}
              />
            </div>
          </div>
          <div
            className={`text-2xl font-extrabold tabular-nums flex items-center gap-1 ${
              isPositive ? 'text-[#178541]' : 'text-[#B91228]'
            }`}
          >
            {isPositive ? (
              <ArrowUpRight className="w-6 h-6" />
            ) : (
              <ArrowDownRight className="w-6 h-6" />
            )}
            <span>{formatPercent(changePct)}</span>
          </div>
          <p className="text-xs text-[#616371] mt-1 tabular-nums">
            Başlangıç: {formatPrice(summary.firstSell, decimalPlaces)} {unit}
          </p>
        </div>
      </div>
    </div>
  );
}
