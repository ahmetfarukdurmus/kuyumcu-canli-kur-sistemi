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
  Database,
  RefreshCw,
  FileText,
  Package,
  Link2,
  Settings2,
  TrendingUp,
  TrendingDown,
  ArrowRight,
  Filter,
} from 'lucide-react';
import { api } from '../services/api';
import { formatPrice, formatInvoiceDate } from '../utils/formatters';

function isJewelryInvoice(inv) {
  const evrak = (inv?.evrakNo || '').trim().toUpperCase();
  if (
    evrak.startsWith('ALS-') ||
    evrak.startsWith('STS-') ||
    evrak.startsWith('TZG-') ||
    evrak.startsWith('KYM-')
  ) {
    return true;
  }
  const aciklama = (inv?.aciklama || '').toUpperCase();
  return aciklama.includes('KYM-');
}

function isJewelryStock(st) {
  const kod = (st?.kod || '').trim().toUpperCase();
  return kod.startsWith('KYM-');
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
  const [onlyJewelry, setOnlyJewelry] = useState(true);
  const [loading, setLoading] = useState(true);
  const [seeding, setSeeding] = useState(false);
  const [showConfig, setShowConfig] = useState(false);
  const [configuring, setConfiguring] = useState(false);
  const [toast, setToast] = useState(null);

  const [configForm, setConfigForm] = useState({
    baseUrl: 'https://apiv4.bilsoft.com',
    vergiNumarasi: '',
    kullaniciAdi: '',
    kullaniciSifre: '',
    donemYil: '2026',
    subeAd: 'Merkez',
  });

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
      showToast('error', err.message || 'Bilsoft verileri alınamadı.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    loadData();
  }, []);

  const handleSeedDemo = async () => {
    setSeeding(true);
    try {
      const res = await api.seedBilsoftDemo();
      showToast('success', res.message || 'Demo verileri yüklendi.');
      await loadData();
    } catch (err) {
      showToast('error', err.message || 'Demo verisi yüklenemedi.');
    } finally {
      setSeeding(false);
    }
  };

  const handleConfigureBilsoft = async (e) => {
    e.preventDefault();
    setConfiguring(true);
    try {
      const st = await api.configureBilsoft(configForm);
      showToast(
        st.isLiveConnected ? 'success' : 'error',
        st.statusMessage || 'Bilsoft bağlantı ayarları güncellendi.'
      );
      await loadData();
    } catch (err) {
      showToast('error', err.message || 'Bağlantı testi başarısız oldu.');
    } finally {
      setConfiguring(false);
    }
  };

  const filteredInvoices = useMemo(() => {
    const all = analysis?.invoices || [];
    if (!onlyJewelry) return all;
    return all.filter(isJewelryInvoice);
  }, [analysis, onlyJewelry]);

  const filteredStocks = useMemo(() => {
    if (!onlyJewelry) return stocks;
    return stocks.filter(isJewelryStock);
  }, [stocks, onlyJewelry]);

  const viewMetrics = useMemo(() => {
    if (!analysis) return null;

    const currentHasSell = Number(analysis.currentHasSellRate ?? 0);
    const purchases = filteredInvoices.filter((i) => i.faturaTuru === 'ALIS');
    const sales = filteredInvoices.filter((i) => i.faturaTuru !== 'ALIS');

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

    if (filteredInvoices.length === 0) {
      headlineMessage = onlyJewelry
        ? 'Kuyumculuk faturası bulunamadı.'
        : 'Henüz analiz edilecek alış/satış faturası bulunmuyor.';
      detailMessage =
        'Bilsoft Demo Verisi Yükle butonuyla örnek kuyumcu faturalarını yükleyebilir veya Tüm Bilsoft Kayıtları filtresine geçebilirsiniz.';
    } else if (netTlProfit > 0 && netHasGrams < 0) {
      headlineMessage = `TL'de +${formatPrice(netTlProfit, 0)} ₺ kârdasınız ama kur artışı nedeniyle sermayeniz has bazında ${formatPrice(netHasGrams, 2)} gr eridi!`;
      detailMessage = `Nominal TL bilançosu kâr gösterse de, sattığınız altını bugünkü Has Altın kuru (${formatPrice(currentHasSell, 2)} ₺/gr) ile yerine koymak için ${formatPrice(Math.abs(netHasValueTodayTl), 0)} ₺ ek sermaye gerekiyor.`;
    } else if (netHasGrams >= 0) {
      headlineMessage = `Gerçek sermayeniz has altın bazında +${formatPrice(netHasGrams, 2)} gr büyüdü (TL Kârı: ${netTlProfit >= 0 ? '+' : ''}${formatPrice(netTlProfit, 0)} ₺).`;
      detailMessage = `Alış ve satış faturalarınızın işlem tarihlerindeki Has Altın karşılıklarına göre bugünkü güncel değerle +${formatPrice(netHasValueTodayTl, 0)} ₺ reel altın sermaye artışı sağladınız.`;
    } else {
      headlineMessage = `Hem TL (${formatPrice(netTlProfit, 0)} ₺) hem Has Altın (${formatPrice(netHasGrams, 2)} gr) bazında açık görünüyor.`;
      detailMessage =
        'Stok alım tutarlarınız mevcut satış faturalarınızın üzerinde; kalan fiziksel stoklar satıldıkça has dengesi pozitife dönecektir.';
    }

    return {
      currentHasSellRate: currentHasSell,
      purchaseCount: purchases.length,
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
  }, [analysis, filteredInvoices, onlyJewelry]);

  const chartData = useMemo(() => {
    return [...filteredInvoices]
      .reverse()
      .map((inv) => ({
        name: inv.evrakNo || `#${inv.id}`,
        date: formatInvoiceDate(inv.fatTarih),
        signedHas: Number(inv.signedHasGrams ?? 0),
        signedTl: Number(inv.signedTl ?? 0),
        hasRate: Number(inv.hasRateAtDate ?? 0),
        tur: inv.faturaTuru,
        unvan: inv.unvan,
      }));
  }, [filteredInvoices]);

  const conn = analysis?.connection;
  const isEroding = Boolean(viewMetrics?.isCapitalEroding);
  const hasInvoices = filteredInvoices.length > 0;

  return (
    <div className="space-y-5">
      {/* Üst Başlık ve Bilsoft Aksiyonları */}
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <div className="flex items-center gap-2.5">
            <h1 className="text-2xl font-extrabold tracking-tight text-[#0F172A]">
              Has Altın Bazlı Gerçek Kâr / Zarar Analizi
            </h1>
            <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full text-[11px] font-bold bg-amber-50 text-amber-800 border border-amber-200">
              <Scale className="w-3 h-3" />
              Bilsoft V4 Entegre
            </span>
          </div>
          <p className="text-sm text-[#475569] mt-0.5">
            Bilsoft alış ve satış faturalarını işlem tarihindeki Has Altın kuruna bölerek TL yanılsamasını ve gerçek altın sermaye değişimini ortaya çıkarır.
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2.5">
          <button
            type="button"
            onClick={() => setShowConfig((v) => !v)}
            className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl bg-white hover:bg-[#F8FAFC] border border-[#E2E8F0] text-xs font-bold text-[#0F172A] shadow-sm transition"
          >
            <Settings2 className="w-3.5 h-3.5 text-[#475569]" />
            <span>Bilsoft Firma Girişi</span>
          </button>

          <button
            type="button"
            disabled={seeding}
            onClick={handleSeedDemo}
            className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl bg-amber-600 hover:bg-amber-700 text-white text-xs font-bold shadow-sm transition disabled:opacity-60"
          >
            <Database className={`w-3.5 h-3.5 ${seeding ? 'animate-pulse' : ''}`} />
            <span>{seeding ? 'Yükleniyor...' : 'Bilsoft Demo Verisi Yükle'}</span>
          </button>

          <button
            type="button"
            onClick={loadData}
            className="p-2 rounded-xl bg-white hover:bg-[#F8FAFC] border border-[#E2E8F0] text-[#475569] hover:text-[#0F172A] shadow-sm transition"
            title="Yenile"
          >
            <RefreshCw className={`w-4 h-4 ${loading ? 'animate-spin' : ''}`} />
          </button>
        </div>
      </div>

      {/* Toast Mesajı */}
      {toast && (
        <div
          className={`flex items-center gap-2 px-4 py-3 rounded-xl border text-sm font-semibold shadow-sm ${
            toast.type === 'success'
              ? 'bg-green-50 border-green-200 text-[#16A34A]'
              : 'bg-red-50 border-red-200 text-[#DC2626]'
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

      {/* Bilsoft V4 Bağlantı Durum Çubuğu */}
      {conn && (
        <div className="bg-white rounded-2xl border border-[#E2E8F0] px-4 py-3 shadow-sm flex flex-wrap items-center justify-between gap-3 text-xs">
          <div className="flex items-center gap-2.5">
            <span
              className={`inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full font-bold border ${
                conn.isLiveConnected
                  ? 'bg-green-50 border-green-200 text-[#16A34A]'
                  : conn.isApiKeyVerified
                  ? 'bg-amber-50 border-amber-200 text-amber-800'
                  : 'bg-slate-50 border-[#E2E8F0] text-[#475569]'
              }`}
            >
              <Link2 className="w-3.5 h-3.5" />
              {conn.isLiveConnected
                ? 'Bilsoft V4 Canlı Bağlı'
                : conn.isApiKeyVerified
                ? `Bilsoft V4 API Anahtarı Doğrulandı (${conn.apiKullaniciAdi})`
                : 'Bilsoft Test Ayna Modu'}
            </span>
            <span className="text-[#475569]">{conn.statusMessage}</span>
          </div>
          <span className="font-mono text-[11px] text-[#475569]">
            {conn.baseUrl}
          </span>
        </div>
      )}

      {/* Bilsoft Firma Girişi Ayar Paneli (İsteğe bağlı açılır) */}
      {showConfig && (
        <form
          onSubmit={handleConfigureBilsoft}
          className="bg-white rounded-2xl border border-amber-200 p-5 shadow-sm space-y-4"
        >
          <div>
            <h3 className="text-sm font-extrabold text-[#0F172A]">
              Bilsoft V4 Canlı Firma Oturumu (/api/Auth/GirisYap)
            </h3>
            <p className="text-xs text-[#475569] mt-0.5">
              API anahtarınız (<code className="font-mono">{conn?.apiKullaniciAdi || 'Bilsoft API'}</code>) üzerinden canlı firma hesabınıza doğrudan bağlanmak için VKN, Bilsoft Kullanıcı Adı ve Şifrenizi girin.
            </p>
          </div>
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3">
            <div>
              <label className="block text-[11px] font-bold text-[#475569] mb-1">
                Vergi Numarası / TCKN
              </label>
              <input
                type="text"
                value={configForm.vergiNumarasi}
                onChange={(e) =>
                  setConfigForm((p) => ({ ...p, vergiNumarasi: e.target.value }))
                }
                placeholder="Örn: 1234567890"
                className="w-full px-3 py-2 bg-[#F8FAFC] border border-[#E2E8F0] rounded-xl text-xs text-[#0F172A]"
              />
            </div>
            <div>
              <label className="block text-[11px] font-bold text-[#475569] mb-1">
                Bilsoft Firma Kullanıcı Adı
              </label>
              <input
                type="text"
                value={configForm.kullaniciAdi}
                onChange={(e) =>
                  setConfigForm((p) => ({ ...p, kullaniciAdi: e.target.value }))
                }
                placeholder="Örn: admin"
                className="w-full px-3 py-2 bg-[#F8FAFC] border border-[#E2E8F0] rounded-xl text-xs text-[#0F172A]"
              />
            </div>
            <div>
              <label className="block text-[11px] font-bold text-[#475569] mb-1">
                Bilsoft Firma Şifresi
              </label>
              <input
                type="password"
                value={configForm.kullaniciSifre}
                onChange={(e) =>
                  setConfigForm((p) => ({ ...p, kullaniciSifre: e.target.value }))
                }
                placeholder="••••••••"
                className="w-full px-3 py-2 bg-[#F8FAFC] border border-[#E2E8F0] rounded-xl text-xs text-[#0F172A]"
              />
            </div>
          </div>
          <div className="flex items-center justify-end gap-2">
            <button
              type="button"
              onClick={() => setShowConfig(false)}
              className="px-3.5 py-2 rounded-xl border border-[#E2E8F0] text-xs font-semibold text-[#475569]"
            >
              Vazgeç
            </button>
            <button
              type="submit"
              disabled={configuring}
              className="px-4 py-2 rounded-xl bg-[#0F172A] hover:bg-slate-800 text-white text-xs font-bold"
            >
              {configuring ? 'Bağlanıyor...' : 'Bilsoft V4 Token Al ve Bağlan'}
            </button>
          </div>
        </form>
      )}

      {/* ANA UYARI / HAS SERMAYE DURUM BANNERI */}
      {viewMetrics && (
        <div
          className={`rounded-2xl border p-5 shadow-sm flex flex-wrap items-center justify-between gap-4 ${
            !hasInvoices
              ? 'bg-white border-[#E2E8F0]'
              : isEroding
              ? 'bg-red-50/70 border-red-200'
              : 'bg-green-50/70 border-green-200'
          }`}
        >
          <div className="flex items-start gap-3.5 max-w-4xl">
            <div
              className={`w-11 h-11 rounded-xl flex items-center justify-center shrink-0 border ${
                !hasInvoices
                  ? 'bg-[#F8FAFC] border-[#E2E8F0] text-[#475569]'
                  : isEroding
                  ? 'bg-red-100 border-red-200 text-[#DC2626]'
                  : 'bg-green-100 border-green-200 text-[#16A34A]'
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
                    ? 'text-[#0F172A]'
                    : isEroding
                    ? 'text-[#DC2626]'
                    : 'text-[#16A34A]'
                }`}
              >
                {viewMetrics.headlineMessage}
              </div>
              <p className="text-xs sm:text-sm text-[#475569] mt-1">
                {viewMetrics.detailMessage}
              </p>
            </div>
          </div>

          <button
            type="button"
            onClick={onNavigateToPos}
            className="inline-flex items-center gap-1.5 px-4 py-2.5 rounded-xl bg-[#0F172A] hover:bg-slate-800 text-white text-xs font-bold shadow-sm transition shrink-0"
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
          <div className="bg-white rounded-2xl border border-[#E2E8F0] p-5 shadow-sm">
            <div className="flex items-center justify-between mb-2">
              <span className="text-xs font-bold uppercase tracking-wider text-[#475569]">
                Nominal TL Kâr / Zarar
              </span>
              <div
                className={`w-8 h-8 rounded-lg flex items-center justify-center border ${
                  viewMetrics.netTlProfit >= 0
                    ? 'bg-green-50 border-green-200 text-[#16A34A]'
                    : 'bg-red-50 border-red-200 text-[#DC2626]'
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
                viewMetrics.netTlProfit >= 0 ? 'text-[#16A34A]' : 'text-[#DC2626]'
              }`}
            >
              {formatSignedTl(viewMetrics.netTlProfit)}
            </div>
            <p className="text-xs text-[#475569] mt-1 tabular-nums">
              Satış: {formatPrice(viewMetrics.totalSalesTl, 0)} ₺ • Alış:{' '}
              {formatPrice(viewMetrics.totalPurchaseTl, 0)} ₺
            </p>
          </div>

          {/* 2. Has Altın Gerçek Sermaye Değişimi */}
          <div
            className={`bg-white rounded-2xl border p-5 shadow-sm ${
              hasInvoices && isEroding ? 'border-red-300' : 'border-[#E2E8F0]'
            }`}
          >
            <div className="flex items-center justify-between mb-2">
              <span className="text-xs font-bold uppercase tracking-wider text-[#475569]">
                Has Altın Sermaye Değişimi
              </span>
              <div
                className={`w-8 h-8 rounded-lg flex items-center justify-center border ${
                  viewMetrics.netHasGrams >= 0
                    ? 'bg-green-50 border-green-200 text-[#16A34A]'
                    : 'bg-red-50 border-red-200 text-[#DC2626]'
                }`}
              >
                <Scale className="w-4 h-4" />
              </div>
            </div>
            <div
              className={`text-2xl font-extrabold tabular-nums ${
                viewMetrics.netHasGrams >= 0 ? 'text-[#16A34A]' : 'text-[#DC2626]'
              }`}
            >
              {formatSignedGrams(viewMetrics.netHasGrams)}
            </div>
            <p className="text-xs text-[#475569] mt-1 tabular-nums">
              Satış: {formatPrice(viewMetrics.totalSalesHasGrams, 2)} gr • Alış:{' '}
              {formatPrice(viewMetrics.totalPurchaseHasGrams, 2)} gr
            </p>
          </div>

          {/* 3. Reel Sermaye Farkının Bugünkü TL Değeri */}
          <div className="bg-white rounded-2xl border border-[#E2E8F0] p-5 shadow-sm">
            <div className="flex items-center justify-between mb-2">
              <span className="text-xs font-bold uppercase tracking-wider text-[#475569]">
                Reel Has Farkı (Bugünkü ₺)
              </span>
              <span className="text-[11px] font-bold px-2 py-0.5 rounded-md bg-amber-50 text-amber-800 border border-amber-200 tabular-nums">
                Has: {formatPrice(viewMetrics.currentHasSellRate, 2)} ₺
              </span>
            </div>
            <div
              className={`text-2xl font-extrabold tabular-nums ${
                viewMetrics.netHasValueTodayTl >= 0 ? 'text-[#16A34A]' : 'text-[#DC2626]'
              }`}
            >
              {formatSignedTl(viewMetrics.netHasValueTodayTl)}
            </div>
            <p className="text-xs text-[#475569] mt-1 tabular-nums">
              TL Yanılsama Farkı: {formatPrice(viewMetrics.nominalVsRealGapTl, 0)} ₺
            </p>
          </div>

          {/* 4. Bilsoft Fatura & Stok Özeti */}
          <div className="bg-white rounded-2xl border border-[#E2E8F0] p-5 shadow-sm">
            <div className="flex items-center justify-between mb-2">
              <span className="text-xs font-bold uppercase tracking-wider text-[#475569]">
                Bilsoft Fatura &amp; Stok
              </span>
              <div className="w-8 h-8 rounded-lg bg-[#F8FAFC] border border-[#E2E8F0] flex items-center justify-center text-[#0F172A]">
                <FileText className="w-4 h-4" />
              </div>
            </div>
            <div className="text-2xl font-extrabold text-[#0F172A] tabular-nums">
              {viewMetrics.salesCount + viewMetrics.purchaseCount}{' '}
              <span className="text-sm font-semibold text-[#475569]">Fatura</span>
            </div>
            <p className="text-xs text-[#475569] mt-1 tabular-nums">
              {viewMetrics.salesCount} Satış • {viewMetrics.purchaseCount} Alış •{' '}
              {filteredStocks.length} Stok Kartı
            </p>
          </div>
        </div>
      )}

      {/* FATURA BAZLI HAS ALTIN AKIŞ GRAFİĞİ */}
      {chartData.length > 0 && (
        <div className="bg-white rounded-2xl border border-[#E2E8F0] p-5 shadow-sm">
          <div className="flex flex-wrap items-center justify-between gap-2 mb-4">
            <div>
              <h2 className="text-base font-extrabold text-[#0F172A]">
                Fatura Bazlı Has Altın (gr) Giriş / Çıkış Hareketi
              </h2>
              <p className="text-xs text-[#475569]">
                Yeşil çubuklar satış faturalarının (+gr Has), kırmızı çubuklar alış faturalarının (-gr Has) işlem tarihindeki Has Altın karşılığını gösterir.
              </p>
            </div>
          </div>

          <div className="h-[250px] w-full">
            <ResponsiveContainer width="100%" height="100%">
              <BarChart data={chartData} margin={{ top: 10, right: 20, left: 5, bottom: 5 }}>
                <CartesianGrid strokeDasharray="3 3" stroke="#E2E8F0" vertical={false} />
                <XAxis
                  dataKey="name"
                  tick={{ fill: '#475569', fontSize: 11 }}
                  axisLine={{ stroke: '#E2E8F0' }}
                  tickLine={false}
                />
                <YAxis
                  tick={{ fill: '#475569', fontSize: 11 }}
                  axisLine={false}
                  tickLine={false}
                  tickFormatter={(v) => `${v} gr`}
                />
                <Tooltip
                  formatter={(value) => [`${formatSignedGrams(value)}`, 'Has Karşılığı']}
                  labelFormatter={(label, payload) => {
                    const row = payload?.[0]?.payload;
                    return row
                      ? `${label} (${row.date}) — ${row.unvan} • Has Kuru: ${formatPrice(row.hasRate, 2)} ₺`
                      : label;
                  }}
                  contentStyle={{
                    backgroundColor: '#FFFFFF',
                    borderColor: '#E2E8F0',
                    borderRadius: '12px',
                    fontSize: '12px',
                  }}
                />
                <ReferenceLine y={0} stroke="#94A3B8" />
                <Bar dataKey="signedHas" radius={[6, 6, 0, 0]} maxBarSize={44}>
                  {chartData.map((entry, idx) => (
                    <Cell
                      key={idx}
                      fill={entry.signedHas >= 0 ? '#16A34A' : '#DC2626'}
                    />
                  ))}
                </Bar>
              </BarChart>
            </ResponsiveContainer>
          </div>
        </div>
      )}

      {/* ALT SEKMELİ TABLO: FATURA HAS DÖKÜMÜ & BİLSOFT STOK KARTLARI */}
      <div className="bg-white rounded-2xl border border-[#E2E8F0] shadow-sm overflow-hidden">
        <div className="px-5 py-3.5 bg-[#F8FAFC] border-b border-[#E2E8F0] flex flex-wrap items-center justify-between gap-3">
          <div className="flex items-center gap-2">
            <button
              type="button"
              onClick={() => setActiveSubTab('invoices')}
              className={`inline-flex items-center gap-1.5 px-3.5 py-1.5 rounded-lg text-xs font-bold border transition ${
                activeSubTab === 'invoices'
                  ? 'bg-[#0F172A] text-white border-[#0F172A]'
                  : 'bg-white text-[#475569] border-[#E2E8F0] hover:text-[#0F172A]'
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
                  ? 'bg-[#0F172A] text-white border-[#0F172A]'
                  : 'bg-white text-[#475569] border-[#E2E8F0] hover:text-[#0F172A]'
              }`}
            >
              <Package className="w-3.5 h-3.5" />
              <span>Bilsoft Stok Kartları ({filteredStocks.length})</span>
            </button>
          </div>

          {/* Kuyum İşlemleri / Tüm Bilsoft Kayıtları Geçiş Filtresi */}
          <div className="inline-flex items-center gap-1 bg-white p-1 rounded-xl border border-[#E2E8F0]">
            <Filter className="w-3.5 h-3.5 text-[#475569] ml-2 mr-1" />
            <button
              type="button"
              onClick={() => setOnlyJewelry(true)}
              className={`px-3 py-1 rounded-lg text-xs font-bold transition ${
                onlyJewelry
                  ? 'bg-amber-600 text-white shadow-sm'
                  : 'text-[#475569] hover:text-[#0F172A]'
              }`}
            >
              Sadece Kuyum İşlemleri
            </button>
            <button
              type="button"
              onClick={() => setOnlyJewelry(false)}
              className={`px-3 py-1 rounded-lg text-xs font-bold transition ${
                !onlyJewelry
                  ? 'bg-[#0F172A] text-white shadow-sm'
                  : 'text-[#475569] hover:text-[#0F172A]'
              }`}
            >
              Tüm Bilsoft Kayıtları ({analysis?.invoices?.length || 0})
            </button>
          </div>
        </div>

        {activeSubTab === 'invoices' ? (
          <div className="overflow-x-auto">
            <table className="w-full text-left border-collapse">
              <thead>
                <tr className="bg-[#F8FAFC] border-b border-[#E2E8F0] text-[11px] font-bold uppercase tracking-wider text-[#475569]">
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
              <tbody className="divide-y divide-[#E2E8F0] text-sm">
                {filteredInvoices.length === 0 ? (
                  <tr>
                    <td colSpan={8} className="py-12 text-center text-[#475569]">
                      Fatura bulunamadı. Başlamak için üstteki{' '}
                      <strong className="text-[#0F172A]">Bilsoft Demo Verisi Yükle</strong>{' '}
                      butonuna tıklayabilirsiniz.
                    </td>
                  </tr>
                ) : (
                  filteredInvoices.map((inv) => {
                    const isAlis = inv.faturaTuru === 'ALIS';
                    return (
                      <tr key={`${inv.id}-${inv.evrakNo}`} className="hover:bg-[#F8FAFC] transition-colors">
                        <td className="py-3 px-4">
                          <span className="font-mono text-xs font-bold px-2 py-0.5 rounded-md bg-[#F8FAFC] border border-[#E2E8F0] text-[#0F172A]">
                            {inv.evrakNo || `#${inv.id}`}
                          </span>
                        </td>
                        <td className="py-3 px-4 text-xs text-[#475569] tabular-nums whitespace-nowrap">
                          {formatInvoiceDate(inv.fatTarih)}
                        </td>
                        <td className="py-3 px-4">
                          <span
                            className={`inline-flex px-2.5 py-0.5 rounded-full text-[11px] font-bold border ${
                              isAlis
                                ? 'bg-red-50 text-[#DC2626] border-red-200'
                                : 'bg-green-50 text-[#16A34A] border-green-200'
                            }`}
                          >
                            {isAlis ? 'ALIŞ' : 'SATIŞ'}
                          </span>
                        </td>
                        <td className="py-3 px-4">
                          <div className="font-bold text-[#0F172A]">{inv.unvan}</div>
                          <div className="text-xs text-[#475569] max-w-md truncate">
                            {inv.aciklama}
                          </div>
                        </td>
                        <td className="py-3 px-4 text-xs font-medium text-[#475569]">
                          {inv.odemeSekli}
                        </td>
                        <td
                          className={`py-3 px-4 text-right font-bold tabular-nums ${
                            isAlis ? 'text-[#DC2626]' : 'text-[#16A34A]'
                          }`}
                        >
                          {isAlis ? '-' : '+'}
                          {formatPrice(inv.gToplam, 2)} ₺
                        </td>
                        <td className="py-3 px-4 text-right text-xs font-semibold text-[#475569] tabular-nums">
                          {formatPrice(inv.hasRateAtDate, 2)} ₺/gr
                        </td>
                        <td
                          className={`py-3 px-4 text-right font-extrabold tabular-nums ${
                            isAlis ? 'text-[#DC2626]' : 'text-[#16A34A]'
                          }`}
                        >
                          {formatSignedGrams(inv.signedHasGrams)}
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
                <tr className="bg-[#F8FAFC] border-b border-[#E2E8F0] text-[11px] font-bold uppercase tracking-wider text-[#475569]">
                  <th className="py-3 px-4">Stok Kodu</th>
                  <th className="py-3 px-4">Ürün Adı</th>
                  <th className="py-3 px-4">Grup</th>
                  <th className="py-3 px-4 text-right">Milyem</th>
                  <th className="py-3 px-4 text-right">Alış Fiyatı</th>
                  <th className="py-3 px-4 text-right">Satış Fiyatı</th>
                  <th className="py-3 px-4 text-right">Birim / KDV</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-[#E2E8F0] text-sm">
                {filteredStocks.length === 0 ? (
                  <tr>
                    <td colSpan={7} className="py-12 text-center text-[#475569]">
                      Kayıtlı Bilsoft stoğu yok. &ldquo;Bilsoft Demo Verisi Yükle&rdquo; ile örnek stokları ekleyebilirsiniz.
                    </td>
                  </tr>
                ) : (
                  filteredStocks.map((st) => (
                    <tr key={`${st.id}-${st.kod}`} className="hover:bg-[#F8FAFC] transition-colors">
                      <td className="py-3 px-4 font-mono text-xs font-bold text-[#475569]">
                        {st.kod}
                      </td>
                      <td className="py-3 px-4">
                        <div className="font-bold text-[#0F172A]">{st.ad}</div>
                        <div className="text-xs text-[#475569]">{st.aciklama}</div>
                      </td>
                      <td className="py-3 px-4 text-xs font-semibold text-[#475569]">
                        {st.grup}
                      </td>
                      <td className="py-3 px-4 text-right font-mono text-xs font-bold text-amber-700">
                        {Number(st.milyem ?? 0.916).toFixed(3)}
                      </td>
                      <td className="py-3 px-4 text-right font-semibold tabular-nums text-[#0F172A]">
                        {formatPrice(st.aFiyat, 2)} ₺
                      </td>
                      <td className="py-3 px-4 text-right font-bold tabular-nums text-[#16A34A]">
                        {formatPrice(st.sFiyat, 2)} ₺
                      </td>
                      <td className="py-3 px-4 text-right text-xs text-[#475569]">
                        {st.birim} • %{st.kdvOran}
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  );
}
