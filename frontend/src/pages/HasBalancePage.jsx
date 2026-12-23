import React, { useEffect, useMemo, useState } from 'react';
import {
  ResponsiveContainer,
  BarChart,
  Bar,
  XAxis,
  YAxis,
  CartesianGrid,
  Tooltip,
  ReferenceLine,
  Cell,
} from 'recharts';
import {
  Scale,
  AlertTriangle,
  CheckCircle2,
  RefreshCw,
  FileText,
  Package,
  Link2,
  TrendingUp,
  TrendingDown,
  ArrowRight,
  Filter,
} from 'lucide-react';
import { api } from '../services/api';
import { formatPrice, formatInvoiceDate } from '../utils/formatters';

function isBozumInvoice(inv) {
  if (inv?.isBozum) return true;
  const evrak = (inv?.evrakNo || '').trim().toUpperCase();
  if (evrak.startsWith('BZM-')) return true;
  const aciklama = (inv?.aciklama || '').toUpperCase();
  return inv?.faturaTuru === 'ALIS' && aciklama.includes('BOZUM');
}

function isJewelryInvoice(inv) {
  if (inv?.isBozum) return true;
  const evrak = (inv?.evrakNo || '').trim().toUpperCase();
  if (
    evrak.startsWith('ALS-') ||
    evrak.startsWith('STS-') ||
    evrak.startsWith('SAT-') ||
    evrak.startsWith('TZG-') ||
    evrak.startsWith('BZM-') ||
    evrak.startsWith('KYM-')
  ) {
    return true;
  }
  const aciklama = (inv?.aciklama || '').toUpperCase();
  return aciklama.includes('KYM-') || aciklama.includes('BOZUM') || aciklama.includes('HAS:');
}

function isJewelryStock(st) {
  if (!st) return false;
  if (st.stockVariantId > 0 || st.stockId > 0) return true;
  const kod = (st?.kod || '').trim().toUpperCase();
  return kod.startsWith('KYM-') || kod.startsWith('V5-');
}

function formatSignedTl(val) {
  const num = Number(val ?? 0);
  const sign = num > 0 ? '+' : '';
  return `${sign}${formatPrice(num, 2)} ₺`;
}

function formatSignedGrams(val) {
  const num = Number(val ?? 0);
  const sign = num > 0 ? '+' : '';
  return `${sign}${formatPrice(num, 2)} gr`;
}

export default function HasBalancePage({ onNavigateToPos }) {
  const [analysis, setAnalysis] = useState(null);
  const [stocks, setStocks] = useState([]);
  const [activeSubTab, setActiveSubTab] = useState('invoices'); // 'invoices' | 'stocks'
  const [onlyJewelry, setOnlyJewelry] = useState(false);
  const [typeFilter, setTypeFilter] = useState('all'); // 'all' | 'sales' | 'purchases'
  const [loading, setLoading] = useState(true);
  const [toast, setToast] = useState(null);

  const showToast = (type, message) => {
    setToast({ type, message });
    setTimeout(() => {
      setToast((prev) => (prev?.message === message ? null : prev));
    }, 4500);
  };

  const loadData = async () => {
    setLoading(true);
    try {
      const [hasData, stockList] = await Promise.all([
        api.getHasAnalysis(),
        api.getBilsoftStocks(),
      ]);
      setAnalysis(hasData);
      setStocks(stockList || []);
    } catch (err) {
      showToast('error', err.message || 'Bilsoft V5 verileri alınamadı.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadData();
  }, []);

  const scopedInvoices = useMemo(() => {
    const all = analysis?.invoices || [];
    if (!onlyJewelry) return all;
    return all.filter(isJewelryInvoice);
  }, [analysis, onlyJewelry]);

  const filteredInvoices = useMemo(() => {
    if (typeFilter === 'sales') {
      return scopedInvoices.filter((i) => i.faturaTuru !== 'ALIS');
    }
    if (typeFilter === 'purchases') {
      return scopedInvoices.filter((i) => i.faturaTuru === 'ALIS');
    }
    return scopedInvoices;
  }, [scopedInvoices, typeFilter]);

  const filteredStocks = useMemo(() => {
    if (!onlyJewelry) return stocks;
    return stocks.filter(isJewelryStock);
  }, [stocks, onlyJewelry]);

  const viewMetrics = useMemo(() => {
    if (!analysis) return null;

    const currentHasSell = Number(analysis.currentHasSellRate ?? 0);
    const purchases = scopedInvoices.filter((i) => i.faturaTuru === 'ALIS');
    const sales = scopedInvoices.filter((i) => i.faturaTuru !== 'ALIS');
    const bozumCount = purchases.filter(isBozumInvoice).length;

    const totalPurchaseTl = purchases.reduce((sum, i) => sum + Number(i.gToplam ?? 0), 0);
    const totalSalesTl = sales.reduce((sum, i) => sum + Number(i.gToplam ?? 0), 0);
    const netTlProfit = totalSalesTl - totalPurchaseTl;

    const totalPurchaseHasGrams = purchases.reduce(
      (sum, i) => sum + Number(i.hasEquivalentGrams ?? 0),
      0
    );
    const totalSalesHasGrams = sales.reduce(
      (sum, i) => sum + Number(i.hasEquivalentGrams ?? 0),
      0
    );
    const netHasGrams = totalSalesHasGrams - totalPurchaseHasGrams;

    const netHasValueTodayTl = netHasGrams * currentHasSell;
    const nominalVsRealGapTl = netTlProfit - netHasValueTodayTl;
    const isCapitalEroding = netHasGrams < 0;

    let headlineMessage;
    let detailMessage;

    if (scopedInvoices.length === 0) {
      headlineMessage = onlyJewelry
        ? 'Kuyumculuk faturası bulunamadı.'
        : 'Henüz analiz edilecek Bilsoft V5 alış/satış faturası bulunmuyor.';
      detailMessage =
        'Tezgah POS veya Bilsoft V5 ekranından satış ya da bozum faturası kestiğinizde analiz burada otomatik güncellenir.';
    } else if (netTlProfit > 0 && netHasGrams < 0) {
      headlineMessage = `TL'de +${formatPrice(netTlProfit, 0)} ₺ kârdasınız ama kur artışı nedeniyle sermayeniz has bazında ${formatPrice(netHasGrams, 2)} gr eridi!`;
      detailMessage = `Nominal TL bilançosu kâr gösterse de, sattığınız altını bugünkü Has Altın kuru (${formatPrice(currentHasSell, 2)} ₺/gr) ile yerine koymak için ${formatPrice(Math.abs(netHasValueTodayTl), 0)} ₺ ek sermaye gerekiyor.`;
    } else if (netHasGrams >= 0) {
      headlineMessage = `Gerçek sermayeniz has altın bazında +${formatPrice(netHasGrams, 2)} gr büyüdü (TL Kârı: ${netTlProfit >= 0 ? '+' : ''}${formatPrice(netTlProfit, 0)} ₺).`;
      detailMessage = `Alış ve satış faturalarınızın işlem tarihlerindeki Has Altın karşılıklarına göre bugünkü güncel değerle +${formatPrice(netHasValueTodayTl, 0)} ₺ reel altın sermaye artışı sağladınız.`;
    } else {
      headlineMessage = `Hem TL (${formatPrice(netTlProfit, 0)} ₺) hem Has Altın (${formatPrice(netHasGrams, 2)} gr) bazında açık görünüyor.`;
      detailMessage =
        'Stok alım ve bozum tutarlarınız mevcut satış faturalarınızın üzerinde; kalan fiziksel stoklar satıldıkça has dengesi pozitife dönecektir.';
    }

    return {
      currentHasSellRate: currentHasSell,
      purchaseCount: purchases.length,
      bozumCount,
      salesCount: sales.length,
      totalPurchaseTl,
      totalSalesTl,
      netTlProfit,
      totalPurchaseHasGrams,
      totalSalesHasGrams,
      netHasGrams,
      netHasValueTodayTl,
      nominalVsRealGapTl,
      isCapitalEroding,
      headlineMessage,
      detailMessage,
    };
  }, [analysis, scopedInvoices, onlyJewelry]);

  const chartData = useMemo(() => {
    return [...filteredInvoices]
      .reverse()
      .map((inv) => {
        const bozum = isBozumInvoice(inv);
        return {
          name: inv.evrakNo || `#${inv.id}`,
          date: formatInvoiceDate(inv.fatTarih),
          signedHas: Number(inv.signedHasGrams ?? 0),
          hasEquivalent: Number(inv.hasEquivalentGrams ?? 0),
          signedTl: Number(inv.signedTl ?? 0),
          gToplam: Number(inv.gToplam ?? 0),
          hasRate: Number(inv.hasRateAtDate ?? 0),
          tur: bozum ? 'ALIŞ / BOZUM' : inv.faturaTuru === 'ALIS' ? 'ALIŞ' : 'SATIŞ',
          isBozum: bozum,
          unvan: inv.unvan,
        };
      });
  }, [filteredInvoices]);

  const conn = analysis?.connection;
  const isEroding = Boolean(viewMetrics?.isCapitalEroding);
  const hasInvoices = scopedInvoices.length > 0;

  return (
    <div className="space-y-5">
      {/* Üst Başlık ve Bilsoft Aksiyonları */}
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <div className="flex items-center gap-2.5">
            <h1 className="text-2xl font-extrabold tracking-tight text-[#010109]">
              Has Altın Bazlı Gerçek Kâr / Zarar Analizi
            </h1>
            <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full text-[11px] font-bold bg-[#E5F0FF] text-[#023E8A] border border-[#B0D2FE]">
              <Scale className="w-3 h-3" />
              Bilsoft V5 Entegre
            </span>
          </div>
          <p className="text-sm text-[#616371] mt-0.5">
            Bilsoft V5 alış/bozum ve satış faturalarını işlem tarihindeki Has Altın kuruna bölerek TL yanılsamasını ve gerçek altın sermaye değişimini ortaya çıkarır.
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2.5">
          <button
            type="button"
            onClick={loadData}
            className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl bg-white hover:bg-[#E5F0FF]/60 border border-[#E4E4E7] hover:border-[#7CB4FD] text-xs font-bold text-[#023E8A] shadow-sm transition"
            title="Bilsoft V5 verilerini yenile"
          >
            <RefreshCw className={`w-3.5 h-3.5 ${loading ? 'animate-spin' : ''}`} />
            <span>Yenile</span>
          </button>
        </div>
      </div>

      {/* Toast Mesajı */}
      {toast && (
        <div
          className={`flex items-center gap-2 px-4 py-3 rounded-xl border text-sm font-semibold shadow-sm ${
            toast.type === 'success'
              ? 'bg-[#ECFCF2] border-[#1EA853]/30 text-[#116130]'
              : 'bg-[#F8D9DF] border-[#E73A41]/30 text-[#B91228]'
          }`}
        >
          {toast.type === 'success' ? (
            <CheckCircle2 className="w-4 h-4 shrink-0" />
          ) : (
            <AlertTriangle className="w-4 h-4 shrink-0" />
          )}
          <span>{toast.message}</span>
        </div>
      )}

      {/* Bilsoft V5 Bağlantı Durum Çubuğu */}
      {conn && (
        <div className="bs-card px-4 py-3 flex flex-wrap items-center justify-between gap-3 text-xs">
          <div className="flex items-center gap-2.5">
            <span
              className={`inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full font-bold border ${
                conn.isLiveConnected
                  ? 'bg-[#ECFCF2] border-[#1EA853]/30 text-[#116130]'
                  : 'bg-[#FFEFC7] border-[#FFA41B]/40 text-[#A95308]'
              }`}
            >
              <Link2 className="w-3.5 h-3.5" />
              {conn.isLiveConnected ? 'Bilsoft V5 Canlı Bağlı' : 'Bilsoft V5 Oturum Bekliyor'}
            </span>
            <span className="text-[#616371]">{conn.statusMessage}</span>
          </div>
          <span className="font-mono text-[11px] text-[#007D8C] font-semibold">
            {conn.baseUrl}
          </span>
        </div>
      )}

      {/* ANA UYARI / HAS SERMAYE DURUM BANNERI */}
      {viewMetrics && (
        <div
          className={`rounded-2xl border p-5 shadow-sm flex flex-wrap items-center justify-between gap-4 ${
            !hasInvoices
              ? 'bg-white border-[#E4E4E7]'
              : isEroding
              ? 'bg-[#F8D9DF]/55 border-[#E73A41]/30'
              : 'bg-[#ECFCF2]/80 border-[#1EA853]/30'
          }`}
        >
          <div className="flex items-start gap-3.5 max-w-4xl">
            <div
              className={`w-11 h-11 rounded-xl flex items-center justify-center shrink-0 border ${
                !hasInvoices
                  ? 'bg-[#E5F0FF] border-[#B0D2FE] text-[#023E8A]'
                  : isEroding
                  ? 'bg-[#F8D9DF] border-[#E73A41]/30 text-[#B91228]'
                  : 'bg-[#ECFCF2] border-[#1EA853]/30 text-[#178541]'
              }`}
            >
              {isEroding ? (
                <AlertTriangle className="w-6 h-6" />
              ) : (
                <CheckCircle2 className="w-6 h-6" />
              )}
            </div>
            <div>
              <div
                className={`text-base sm:text-lg font-extrabold leading-snug ${
                  !hasInvoices
                    ? 'text-[#010109]'
                    : isEroding
                    ? 'text-[#B91228]'
                    : 'text-[#116130]'
                }`}
              >
                {viewMetrics.headlineMessage}
              </div>
              <p className="text-xs sm:text-sm text-[#494D5F] mt-1">
                {viewMetrics.detailMessage}
              </p>
            </div>
          </div>

          <button
            type="button"
            onClick={onNavigateToPos}
            className="inline-flex items-center gap-1.5 px-4 py-2.5 rounded-xl bg-[#F48220] hover:bg-[#E16F0B] text-white text-xs font-bold shadow-sm transition shrink-0"
          >
            <span>Tezgah POS&apos;a Git</span>
            <ArrowRight className="w-3.5 h-3.5" />
          </button>
        </div>
      )}

      {/* 4 KARŞILAŞTIRMA KPI KARTI */}
      {viewMetrics && (
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
          {/* 1. Nominal TL Kâr/Zarar */}
          <div className="bs-card-hover p-5">
            <div className="flex items-center justify-between mb-2">
              <span className="text-xs font-bold uppercase tracking-wider text-[#616371]">
                Nominal TL Kâr / Zarar
              </span>
              <div
                className={`w-8 h-8 rounded-lg flex items-center justify-center border ${
                  viewMetrics.netTlProfit >= 0
                    ? 'bg-[#ECFCF2] border-[#1EA853]/30 text-[#178541]'
                    : 'bg-[#F8D9DF] border-[#E73A41]/30 text-[#B91228]'
                }`}
              >
                {viewMetrics.netTlProfit >= 0 ? (
                  <TrendingUp className="w-4 h-4" />
                ) : (
                  <TrendingDown className="w-4 h-4" />
                )}
              </div>
            </div>
            <div
              className={`text-2xl font-extrabold tabular-nums ${
                viewMetrics.netTlProfit >= 0 ? 'text-[#178541]' : 'text-[#B91228]'
              }`}
            >
              {formatSignedTl(viewMetrics.netTlProfit)}
            </div>
            <p className="text-xs text-[#616371] mt-1 tabular-nums">
              Satış: {formatPrice(viewMetrics.totalSalesTl, 0)} ₺ • Alış:{' '}
              {formatPrice(viewMetrics.totalPurchaseTl, 0)} ₺
            </p>
          </div>

          {/* 2. Has Altın Gerçek Sermaye Değişimi */}
          <div
            className={`bs-card-hover p-5 ${
              hasInvoices && isEroding ? '!border-[#E73A41]/50' : ''
            }`}
          >
            <div className="flex items-center justify-between mb-2">
              <span className="text-xs font-bold uppercase tracking-wider text-[#616371]">
                Has Altın Sermaye Değişimi
              </span>
              <div
                className={`w-8 h-8 rounded-lg flex items-center justify-center border ${
                  viewMetrics.netHasGrams >= 0
                    ? 'bg-[#ECFCF2] border-[#1EA853]/30 text-[#178541]'
                    : 'bg-[#F8D9DF] border-[#E73A41]/30 text-[#B91228]'
                }`}
              >
                <Scale className="w-4 h-4" />
              </div>
            </div>
            <div
              className={`text-2xl font-extrabold tabular-nums ${
                viewMetrics.netHasGrams >= 0 ? 'text-[#178541]' : 'text-[#B91228]'
              }`}
            >
              {formatSignedGrams(viewMetrics.netHasGrams)}
            </div>
            <p className="text-xs text-[#616371] mt-1 tabular-nums">
              Satış: {formatPrice(viewMetrics.totalSalesHasGrams, 2)} gr • Alış:{' '}
              {formatPrice(viewMetrics.totalPurchaseHasGrams, 2)} gr
            </p>
          </div>

          {/* 3. Reel Sermaye Farkının Bugünkü TL Değeri */}
          <div className="bs-card-hover p-5">
            <div className="flex items-center justify-between mb-2">
              <span className="text-xs font-bold uppercase tracking-wider text-[#616371]">
                Reel Has Farkı (Bugünkü ₺)
              </span>
              <span className="text-[11px] font-bold px-2 py-0.5 rounded-md bg-[#FFF4D8] text-[#A95308] border border-[#FFD583] tabular-nums">
                Has: {formatPrice(viewMetrics.currentHasSellRate, 2)} ₺
              </span>
            </div>
            <div
              className={`text-2xl font-extrabold tabular-nums ${
                viewMetrics.netHasValueTodayTl >= 0 ? 'text-[#178541]' : 'text-[#B91228]'
              }`}
            >
              {formatSignedTl(viewMetrics.netHasValueTodayTl)}
            </div>
            <p className="text-xs text-[#616371] mt-1 tabular-nums">
              TL Yanılsama Farkı: {formatPrice(viewMetrics.nominalVsRealGapTl, 0)} ₺
            </p>
          </div>

          {/* 4. Bilsoft Fatura & Stok Özeti */}
          <div className="bs-card-hover p-5">
            <div className="flex items-center justify-between mb-2">
              <span className="text-xs font-bold uppercase tracking-wider text-[#616371]">
                Bilsoft Fatura &amp; Stok
              </span>
              <div className="w-8 h-8 rounded-lg bg-[#E5F0FF] border border-[#B0D2FE] flex items-center justify-center text-[#023E8A]">
                <FileText className="w-4 h-4" />
              </div>
            </div>
            <div className="text-2xl font-extrabold text-[#010109] tabular-nums">
              {viewMetrics.salesCount + viewMetrics.purchaseCount}{' '}
              <span className="text-sm font-semibold text-[#616371]">Fatura</span>
            </div>
            <p className="text-xs text-[#616371] mt-1 tabular-nums">
              {viewMetrics.salesCount} Satış • {viewMetrics.purchaseCount} Alış
              {viewMetrics.bozumCount > 0 ? ` (${viewMetrics.bozumCount} Bozum)` : ''} •{' '}
              {filteredStocks.length} Stok Kartı
            </p>
          </div>
        </div>
      )}

      {/* FATURA BAZLI HAS ALTIN AKIŞ GRAFİĞİ */}
      {scopedInvoices.length > 0 && (
        <div className="bs-card p-5">
          <div className="flex flex-wrap items-center justify-between gap-3 mb-4">
            <div>
              <h2 className="text-base font-extrabold text-[#010109]">
                Fatura Bazlı Has Altın (gr) Giriş / Çıkış Hareketi
              </h2>
              <p className="text-xs text-[#616371]">
                <span className="font-bold text-[#178541]">Yeşil:</span> Satış (+gr Has) •{' '}
                <span className="font-bold text-[#B91228]">Kırmızı:</span> Toptan Alış (-gr Has) •{' '}
                <span className="font-bold text-[#E16F0B]">Turuncu:</span> Müşteri Bozumu / Alış (BZM-)
              </p>
            </div>

            {/* Üst İşlem Türü Filtresi: Tümü / Satışlar / Alış & Bozumlar */}
            <div className="inline-flex items-center gap-1 bg-[#F3F3F4] p-1 rounded-xl border border-[#E4E4E7]">
              <button
                type="button"
                onClick={() => setTypeFilter('all')}
                className={`px-3 py-1 rounded-lg text-xs font-bold transition ${
                  typeFilter === 'all'
                    ? 'bg-[#023E8A] text-white shadow-sm'
                    : 'text-[#616371] hover:text-[#023E8A]'
                }`}
              >
                Tümü ({scopedInvoices.length})
              </button>
              <button
                type="button"
                onClick={() => setTypeFilter('sales')}
                className={`px-3 py-1 rounded-lg text-xs font-bold transition ${
                  typeFilter === 'sales'
                    ? 'bg-[#1EA853] text-white shadow-sm'
                    : 'text-[#616371] hover:text-[#178541]'
                }`}
              >
                Satışlar ({viewMetrics?.salesCount || 0})
              </button>
              <button
                type="button"
                onClick={() => setTypeFilter('purchases')}
                className={`px-3 py-1 rounded-lg text-xs font-bold transition ${
                  typeFilter === 'purchases'
                    ? 'bg-[#F48220] text-white shadow-sm'
                    : 'text-[#616371] hover:text-[#E16F0B]'
                }`}
              >
                Alış / Bozumlar ({viewMetrics?.purchaseCount || 0})
              </button>
            </div>
          </div>

          {chartData.length === 0 ? (
            <div className="h-[180px] flex items-center justify-center text-xs font-semibold text-[#616371] bg-[#F3F3F4] rounded-xl border border-dashed border-[#E4E4E7]">
              Seçili filtrede gösterilecek fatura bulunmuyor.
            </div>
          ) : (
            <div className="h-[250px] w-full">
              <ResponsiveContainer width="100%" height="100%">
                <BarChart data={chartData} margin={{ top: 10, right: 20, left: 5, bottom: 5 }}>
                  <CartesianGrid strokeDasharray="3 3" stroke="#E4E4E7" vertical={false} />
                  <XAxis
                    dataKey="name"
                    tick={{ fill: '#616371', fontSize: 11 }}
                    axisLine={{ stroke: '#E4E4E7' }}
                    tickLine={false}
                  />
                  <YAxis
                    tick={{ fill: '#616371', fontSize: 11 }}
                    axisLine={false}
                    tickLine={false}
                    tickFormatter={(v) => `${v} gr`}
                  />
                  <Tooltip
                    formatter={(value, _name, item) => {
                      const row = item?.payload;
                      if (row?.isBozum) {
                        return [
                          `${formatSignedGrams(value)} (Kasaya Giren: +${formatPrice(row.hasEquivalent, 3)} gr Has • Ödenen: ${formatPrice(row.gToplam, 2)} ₺)`,
                          'ALIŞ / BOZUM',
                        ];
                      }
                      return [
                        `${formatSignedGrams(value)} (${formatPrice(row?.gToplam ?? 0, 2)} ₺)`,
                        row?.tur || 'Has Karşılığı',
                      ];
                    }}
                    labelFormatter={(label, payload) => {
                      const row = payload?.[0]?.payload;
                      return row
                        ? `[${row.tur}] ${label} (${row.date}) — ${row.unvan} • Has Kuru: ${formatPrice(row.hasRate, 2)} ₺`
                        : label;
                    }}
                    contentStyle={{
                      backgroundColor: '#FFFFFF',
                      borderColor: '#E4E4E7',
                      borderRadius: '12px',
                      fontSize: '12px',
                    }}
                  />
                  <ReferenceLine y={0} stroke="#A6AAB4" />
                  <Bar dataKey="signedHas" radius={[6, 6, 0, 0]} maxBarSize={44}>
                    {chartData.map((entry, idx) => (
                      <Cell
                        key={idx}
                        fill={
                          entry.isBozum
                            ? '#F48220'
                            : entry.signedHas >= 0
                            ? '#1EA853'
                            : '#E73A41'
                        }
                      />
                    ))}
                  </Bar>
                </BarChart>
              </ResponsiveContainer>
            </div>
          )}
        </div>
      )}

      {/* ALT SEKMELİ TABLO: FATURA HAS DÖKÜMÜ & BİLSOFT STOK KARTLARI */}
      <div className="bs-card overflow-hidden">
        <div className="px-5 py-3.5 bg-[#F3F3F4] border-b border-[#E4E4E7] flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2">
            <button
              type="button"
              onClick={() => setActiveSubTab('invoices')}
              className={`inline-flex items-center gap-1.5 px-3.5 py-1.5 rounded-lg text-xs font-bold border transition ${
                activeSubTab === 'invoices'
                  ? 'bg-[#023E8A] text-white border-[#023E8A]'
                  : 'bg-white text-[#494D5F] border-[#E4E4E7] hover:text-[#023E8A]'
              }`}
            >
              <FileText className="w-3.5 h-3.5" />
              <span>Fatura Has Analiz Dökümü ({filteredInvoices.length})</span>
            </button>

            <button
              type="button"
              onClick={() => setActiveSubTab('stocks')}
              className={`inline-flex items-center gap-1.5 px-3.5 py-1.5 rounded-lg text-xs font-bold border transition ${
                activeSubTab === 'stocks'
                  ? 'bg-[#023E8A] text-white border-[#023E8A]'
                  : 'bg-white text-[#494D5F] border-[#E4E4E7] hover:text-[#023E8A]'
              }`}
            >
              <Package className="w-3.5 h-3.5" />
              <span>Bilsoft Stok Kartları ({filteredStocks.length})</span>
            </button>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            {/* Tablo üstü hızlı tür filtresi (Fatura sekmesindeyken) */}
            {activeSubTab === 'invoices' && (
              <div className="inline-flex items-center gap-1 bg-white p-1 rounded-xl border border-[#E4E4E7]">
                <button
                  type="button"
                  onClick={() => setTypeFilter('all')}
                  className={`px-2.5 py-1 rounded-lg text-xs font-bold transition ${
                    typeFilter === 'all'
                      ? 'bg-[#023E8A] text-white'
                      : 'text-[#616371] hover:text-[#023E8A]'
                  }`}
                >
                  Tümü
                </button>
                <button
                  type="button"
                  onClick={() => setTypeFilter('sales')}
                  className={`px-2.5 py-1 rounded-lg text-xs font-bold transition ${
                    typeFilter === 'sales'
                      ? 'bg-[#1EA853] text-white'
                      : 'text-[#616371] hover:text-[#178541]'
                  }`}
                >
                  Satışlar
                </button>
                <button
                  type="button"
                  onClick={() => setTypeFilter('purchases')}
                  className={`px-2.5 py-1 rounded-lg text-xs font-bold transition ${
                    typeFilter === 'purchases'
                      ? 'bg-[#F48220] text-white'
                      : 'text-[#616371] hover:text-[#E16F0B]'
                  }`}
                >
                  Alış / Bozumlar
                </button>
              </div>
            )}

            {/* Kuyum İşlemleri / Tüm Bilsoft Kayıtları Geçiş Filtresi */}
            <div className="inline-flex items-center gap-1 bg-white p-1 rounded-xl border border-[#E4E4E7]">
              <Filter className="w-3.5 h-3.5 text-[#616371] ml-2 mr-1" />
              <button
                type="button"
                onClick={() => setOnlyJewelry(true)}
                className={`px-3 py-1 rounded-lg text-xs font-bold transition ${
                  onlyJewelry
                    ? 'bg-[#F48220] text-white shadow-sm'
                    : 'text-[#616371] hover:text-[#010109]'
                }`}
              >
                Sadece Kuyum İşlemleri
              </button>
              <button
                type="button"
                onClick={() => setOnlyJewelry(false)}
                className={`px-3 py-1 rounded-lg text-xs font-bold transition ${
                  !onlyJewelry
                    ? 'bg-[#023E8A] text-white shadow-sm'
                    : 'text-[#616371] hover:text-[#010109]'
                }`}
              >
                Tüm Bilsoft Kayıtları ({analysis?.invoices?.length || 0})
              </button>
            </div>
          </div>
        </div>

        {activeSubTab === 'invoices' ? (
          <div className="overflow-x-auto">
            <table className="w-full text-left border-collapse">
              <thead>
                <tr className="bg-[#E5F0FF]/45 border-b border-[#E4E4E7] text-[11px] font-bold uppercase tracking-wider text-[#023E8A]">
                  <th className="py-3 px-4">Evrak No</th>
                  <th className="py-3 px-4">Tarih</th>
                  <th className="py-3 px-4">Tür</th>
                  <th className="py-3 px-4">Cari / Müşteri</th>
                  <th className="py-3 px-4">Ödeme</th>
                  <th className="py-3 px-4 text-right">Fatura Tutarı (₺)</th>
                  <th className="py-3 px-4 text-right">Tarihteki Has Kuru</th>
                  <th className="py-3 px-4 text-right">Has Karşılığı (gr)</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#E4E4E7] text-sm">
                {filteredInvoices.length === 0 ? (
                  <tr>
                    <td colSpan={8} className="py-12 text-center text-[#616371]">
                      Gösterilecek Bilsoft V5 faturası bulunamadı. Tezgah POS veya Stok, Rapor &amp; Ayarlar ekranından satış ya da bozum faturası kesebilirsiniz.
                    </td>
                  </tr>
                ) : (
                  filteredInvoices.map((inv) => {
                    const isAlis = inv.faturaTuru === 'ALIS';
                    const isBozum = isBozumInvoice(inv);
                    return (
                      <tr key={`${inv.id}-${inv.evrakNo}`} className="even:bg-[#F3F3F4]/35 hover:bg-[#E5F0FF]/30 transition-colors">
                        <td className="py-3 px-4">
                          <span
                            className={`font-mono text-xs font-bold px-2 py-0.5 rounded-md border ${
                              isBozum
                                ? 'bg-[#FFF4D8] border-[#FFD583] text-[#A95308]'
                                : 'bg-[#F3F3F4] border-[#E4E4E7] text-[#010109]'
                            }`}
                          >
                            {inv.evrakNo || `#${inv.id}`}
                          </span>
                        </td>
                        <td className="py-3 px-4 text-xs text-[#616371] tabular-nums whitespace-nowrap">
                          {formatInvoiceDate(inv.fatTarih)}
                        </td>
                        <td className="py-3 px-4 whitespace-nowrap">
                          <span
                            className={`inline-flex px-2.5 py-0.5 rounded-full text-[11px] font-bold border ${
                              isBozum
                                ? 'bg-[#FFEFC7] text-[#A95308] border-[#F48220]/40'
                                : isAlis
                                ? 'bg-[#F8D9DF] text-[#B91228] border-[#E73A41]/30'
                                : 'bg-[#ECFCF2] text-[#178541] border-[#1EA853]/30'
                            }`}
                          >
                            {isBozum ? 'ALIŞ / BOZUM' : isAlis ? 'ALIŞ' : 'SATIŞ'}
                          </span>
                        </td>
                        <td className="py-3 px-4">
                          <div className="font-bold text-[#010109]">{inv.unvan}</div>
                          <div className="text-xs text-[#616371] max-w-md truncate">
                            {inv.aciklama}
                          </div>
                        </td>
                        <td className="py-3 px-4 text-xs font-medium text-[#616371]">
                          {inv.odemeSekli}
                        </td>
                        <td
                          className={`py-3 px-4 text-right font-bold tabular-nums ${
                            isBozum
                              ? 'text-[#E16F0B]'
                              : isAlis
                              ? 'text-[#B91228]'
                              : 'text-[#178541]'
                          }`}
                        >
                          {isAlis ? '-' : '+'}
                          {formatPrice(inv.gToplam, 2)} ₺
                          {isBozum && (
                            <div className="text-[10px] font-semibold text-[#A95308]">
                              Müşteriye Ödenen
                            </div>
                          )}
                        </td>
                        <td className="py-3 px-4 text-right text-xs font-semibold text-[#616371] tabular-nums">
                          {formatPrice(inv.hasRateAtDate, 2)} ₺/gr
                        </td>
                        <td
                          className={`py-3 px-4 text-right font-extrabold tabular-nums ${
                            isBozum
                              ? 'text-[#E16F0B]'
                              : isAlis
                              ? 'text-[#B91228]'
                              : 'text-[#178541]'
                          }`}
                        >
                          <div>{formatSignedGrams(inv.signedHasGrams)}</div>
                          {isBozum && (
                            <div className="text-[10px] font-bold text-[#A95308]">
                              Kasaya: +{formatPrice(inv.hasEquivalentGrams, 3)} gr Has
                            </div>
                          )}
                        </td>
                      </tr>
                    );
                  })
                )}
              </tbody>
            </table>
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-left border-collapse">
              <thead>
                <tr className="bg-[#E5F0FF]/45 border-b border-[#E4E4E7] text-[11px] font-bold uppercase tracking-wider text-[#023E8A]">
                  <th className="py-3 px-4">Stok Kodu</th>
                  <th className="py-3 px-4">Ürün Adı</th>
                  <th className="py-3 px-4">Grup</th>
                  <th className="py-3 px-4 text-right">Milyem</th>
                  <th className="py-3 px-4 text-right">Alış Fiyatı</th>
                  <th className="py-3 px-4 text-right">Satış Fiyatı</th>
                  <th className="py-3 px-4 text-right">Birim / KDV</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#E4E4E7] text-sm">
                {filteredStocks.length === 0 ? (
                  <tr>
                    <td colSpan={7} className="py-12 text-center text-[#616371]">
                      Kayıtlı Bilsoft V5 stoğu bulunamadı. Stok, Rapor &amp; Ayarlar &rarr; Envanter sekmesinden yeni stok ekleyebilirsiniz.
                    </td>
                  </tr>
                ) : (
                  filteredStocks.map((st) => {
                    const buyPrice = Number(st.aFiyat ?? st.purchasePrice ?? st.buyPrice ?? 0);
                    const sellPrice = Number(st.sFiyat ?? st.salePrice ?? st.sellPrice ?? 0);
                    return (
                      <tr key={`${st.id}-${st.kod}`} className="even:bg-[#F3F3F4]/35 hover:bg-[#E5F0FF]/30 transition-colors">
                        <td className="py-3 px-4 font-mono text-xs font-bold text-[#494D5F]">
                          {st.kod}
                        </td>
                        <td className="py-3 px-4">
                          <div className="font-bold text-[#010109]">{st.ad}</div>
                          <div className="text-xs text-[#616371]">{st.aciklama}</div>
                        </td>
                        <td className="py-3 px-4 text-xs font-semibold text-[#616371]">
                          {st.grup}
                        </td>
                        <td className="py-3 px-4 text-right font-mono text-xs font-bold text-[#007D8C]">
                          {Number(st.milyem ?? 0.916).toFixed(3)}
                        </td>
                        <td className="py-3 px-4 text-right font-semibold tabular-nums">
                          {buyPrice > 0 ? (
                            <span className="text-[#010109]">{formatPrice(buyPrice, 2)} ₺</span>
                          ) : (
                            <span className="text-[#808392] font-normal">0,00 ₺</span>
                          )}
                        </td>
                        <td className="py-3 px-4 text-right font-bold tabular-nums">
                          {sellPrice > 0 ? (
                            <span className="text-[#178541]">{formatPrice(sellPrice, 2)} ₺</span>
                          ) : (
                            <span className="text-[#808392] font-normal">0,00 ₺</span>
                          )}
                        </td>
                        <td className="py-3 px-4 text-right text-xs text-[#616371]">
                          {st.birim} • %{st.kdvOran}
                        </td>
                      </tr>
                    );
                  })
                )}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  );
}
