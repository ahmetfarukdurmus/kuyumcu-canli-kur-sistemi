import React, { useEffect, useMemo, useState } from 'react';
import {
  Lock,
  Unlock,
  Clock,
  ShieldAlert,
  CheckCircle2,
  Plus,
  Trash2,
  CreditCard,
  Banknote,
  Building2,
  Send,
  Sparkles,
  Scale,
  ArrowRight,
} from 'lucide-react';
import { api } from '../services/api';
import { formatPrice } from '../utils/formatters';

const PURITY_OPTIONS = [
  { label: '24 Ayar / Has (0.995)', milyem: 0.995 },
  { label: '22 Ayar (0.916)', milyem: 0.916 },
  { label: '18 Ayar (0.750)', milyem: 0.75 },
  { label: '14 Ayar (0.585)', milyem: 0.585 },
  { label: '8 Ayar (0.333)', milyem: 0.333 },
];

const PAYMENT_OPTIONS = [
  { id: 'NAKIT', label: 'Nakit', defaultCommission: 0, icon: Banknote },
  { id: 'HAVALE', label: 'Havale / EFT', defaultCommission: 0, icon: Building2 },
  { id: 'KART_TEK', label: 'Kart Tek Çekim POS', defaultCommission: 2.5, icon: CreditCard },
  { id: 'KART_TAKSIT', label: 'Kart Taksitli POS', defaultCommission: 5.5, icon: CreditCard },
];

export default function CounterPosPage({ rates, onNavigateToAnalysis }) {
  const [stocks, setStocks] = useState([]);
  const [rateLock, setRateLock] = useState(null);
  const [remainingSec, setRemainingSec] = useState(0);
  const [locking, setLocking] = useState(false);

  // Satılan Ürün Formu
  const [customerName, setCustomerName] = useState('Perakende Müşteri');
  const [selectedStockCode, setSelectedStockCode] = useState('');
  const [productName, setProductName] = useState('22 Ayar Adana Burma Bilezik');
  const [grams, setGrams] = useState('20');
  const [purityMilyem, setPurityMilyem] = useState(0.916);
  const [laborFeeTl, setLaborFeeTl] = useState('4500');
  const [discountTl, setDiscountTl] = useState('0');
  const [minMarginPercent, setMinMarginPercent] = useState('2.0');

  // Hurda Altın Bozumu (Takas) Satırları
  const [scrapLines, setScrapLines] = useState([
    { id: 1, label: '22 Ayar Hurda', grams: '5', milyem: 0.916 },
  ]);

  // Ödeme & POS Komisyonu
  const [paymentMethod, setPaymentMethod] = useState('NAKIT');
  const [posCommissionPercent, setPosCommissionPercent] = useState('0');

  // İşlem sonucu
  const [submitting, setSubmitting] = useState(false);
  const [checkoutResult, setCheckoutResult] = useState(null);
  const [errorMsg, setErrorMsg] = useState('');

  useEffect(() => {
    api
      .getBilsoftStocks()
      .then((list) => setStocks(list || []))
      .catch(() => {});
  }, []);

  // 60 Saniyelik Geri Sayım Sayacı
  useEffect(() => {
    if (!rateLock?.expiresAtUtc) {
      setRemainingSec(0);
      return undefined;
    }

    const updateCountdown = () => {
      const diff = Math.ceil(
        (new Date(rateLock.expiresAtUtc).getTime() - Date.now()) / 1000
      );
      setRemainingSec(Math.max(0, diff));
    };

    updateCountdown();
    const timer = setInterval(updateCountdown, 250);
    return () => clearInterval(timer);
  }, [rateLock]);

  const liveHas = useMemo(
    () => rates.find((r) => r.code === 'HAS') || null,
    [rates]
  );

  const isLockActive = Boolean(rateLock && remainingSec > 0);
  const activeHasSell = isLockActive
    ? Number(rateLock.hasSell)
    : Number(liveHas?.finalSell ?? 6133);
  const activeHasBuy = isLockActive
    ? Number(rateLock.hasBuy)
    : Number(liveHas?.finalBuy ?? 6079);

  const handleLockRate = async () => {
    setLocking(true);
    setErrorMsg('');
    try {
      const locked = await api.lockPosRate();
      setRateLock(locked);
      setRemainingSec(locked.durationSeconds || 60);
    } catch (err) {
      setErrorMsg(err.message || 'Kur kilitlenemedi.');
    } finally {
      setLocking(false);
    }
  };

  const handleUnlockRate = () => {
    setRateLock(null);
    setRemainingSec(0);
  };

  const handleSelectStock = (stockId) => {
    setSelectedStockCode(stockId);
    const found = stocks.find((s) => String(s.id) === String(stockId));
    if (found) {
      setProductName(found.ad);
      setGrams(String(found.gramAgirlik || 1));
      setPurityMilyem(Number(found.milyem || 0.916));
    }
  };

  const handlePaymentSelect = (opt) => {
    setPaymentMethod(opt.id);
    setPosCommissionPercent(String(opt.defaultCommission));
  };

  const addScrapLine = () => {
    setScrapLines((prev) => [
      ...prev,
      { id: Date.now(), label: '14 Ayar Hurda', grams: '0', milyem: 0.585 },
    ]);
  };

  const updateScrapLine = (id, patch) => {
    setScrapLines((prev) =>
      prev.map((line) => (line.id === id ? { ...line, ...patch } : line))
    );
  };

  const removeScrapLine = (id) => {
    setScrapLines((prev) => prev.filter((line) => line.id !== id));
  };

  // Canlı Hesaplama Özeti
  const calc = useMemo(() => {
    const gr = Math.max(0, Number(grams) || 0);
    const milyem = Number(purityMilyem) || 0.916;
    const labor = Math.max(0, Number(laborFeeTl) || 0);
    const discount = Math.max(0, Number(discountTl) || 0);
    const minMargin = Math.max(0, Number(minMarginPercent) || 0);
    const commPct = paymentMethod.startsWith('KART')
      ? Math.max(0, Number(posCommissionPercent) || 0)
      : 0;

    const pureGoldSold = gr * milyem;
    const productGoldCostTl = pureGoldSold * activeHasSell;
    const grossSalePriceTl = Math.max(0, productGoldCostTl + labor - discount);

    const scrapPureHasGrams = scrapLines.reduce((acc, line) => {
      const sg = Math.max(0, Number(line.grams) || 0);
      const sm = Number(line.milyem) || 0;
      return acc + sg * sm;
    }, 0);
    const scrapDeductionTl = scrapPureHasGrams * activeHasBuy;

    const netCollectibleTl = Math.max(0, grossSalePriceTl - scrapDeductionTl);
    const posCommissionTl = netCollectibleTl * (commPct / 100);
    const effectiveNetRevenueTl = grossSalePriceTl - posCommissionTl;
    const minimumAllowedSaleTl = productGoldCostTl * (1 + minMargin / 100);

    const isBelowMinMargin = gr > 0 && effectiveNetRevenueTl < minimumAllowedSaleTl;
    const shortageTl = Math.max(0, minimumAllowedSaleTl - effectiveNetRevenueTl);
    const netProfitTl = effectiveNetRevenueTl - productGoldCostTl;
    const netProfitHasGrams = activeHasSell > 0 ? netProfitTl / activeHasSell : 0;

    return {
      pureGoldSold,
      productGoldCostTl,
      grossSalePriceTl,
      scrapPureHasGrams,
      scrapDeductionTl,
      netCollectibleTl,
      posCommissionTl,
      effectiveNetRevenueTl,
      minimumAllowedSaleTl,
      isBelowMinMargin,
      shortageTl,
      netProfitTl,
      netProfitHasGrams,
      commPct,
    };
  }, [
    grams,
    purityMilyem,
    laborFeeTl,
    discountTl,
    minMarginPercent,
    paymentMethod,
    posCommissionPercent,
    scrapLines,
    activeHasSell,
    activeHasBuy,
  ]);

  const handleCheckout = async () => {
    if (calc.isBelowMinMargin) return;
    setSubmitting(true);
    setErrorMsg('');
    setCheckoutResult(null);

    try {
      const payload = {
        lockId: isLockActive ? rateLock.lockId : null,
        customerName: customerName.trim() || 'Perakende Müşteri',
        productName: productName.trim() || 'Kuyumcu Satış Ürünü',
        productCode: selectedStockCode || null,
        grams: Number(grams) || 0,
        purityMilyem: Number(purityMilyem) || 0.916,
        laborFeeTl: Number(laborFeeTl) || 0,
        discountTl: Number(discountTl) || 0,
        minMarginPercent: Number(minMarginPercent) || 2.0,
        paymentMethod,
        posCommissionPercent: calc.commPct,
        scrapLines: scrapLines
          .filter((l) => Number(l.grams) > 0)
          .map((l) => ({
            label: l.label,
            grams: Number(l.grams),
            milyem: Number(l.milyem),
          })),
      };

      const res = await api.checkoutPos(payload);
      setCheckoutResult(res);
      if (res.success) {
        setRateLock(null);
        setRemainingSec(0);
      }
    } catch (err) {
      setErrorMsg(err.message || 'Satış işlemi tamamlanamadı.');
    } finally {
      setSubmitting(false);
    }
  };

  const lockProgressPct = Math.min(100, Math.max(0, (remainingSec / 60) * 100));

  return (
    <div className="space-y-5">
      {/* Üst Başlık ve 60 Saniye Kur Kilidi Barı */}
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <div className="flex items-center gap-2.5">
            <h1 className="text-2xl font-extrabold tracking-tight text-[#0F172A]">
              60 Saniye Kur Kilitli Tezgah POS Ekranı
            </h1>
            <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full text-[11px] font-bold bg-green-50 text-[#16A34A] border border-green-200">
              <Sparkles className="w-3 h-3" />
              Zararına Satış Korumalı
            </span>
          </div>
          <p className="text-sm text-[#475569] mt-0.5">
            Pazarlık sırasında kuru 60 saniye sabitleyin, hurda altın bozumunu milyemle hesaplayın ve tek tıkla Bilsoft faturasına işleyin.
          </p>
        </div>

        {/* 60 Saniye Kur Kilidi Kontrol Kartı */}
        <div
          className={`flex items-center gap-3 px-4 py-2.5 rounded-2xl border shadow-sm transition ${
            isLockActive
              ? remainingSec <= 15
                ? 'bg-amber-50 border-amber-300'
                : 'bg-green-50 border-green-300'
              : 'bg-white border-[#E2E8F0]'
          }`}
        >
          <div className="tabular-nums">
            <div className="text-[11px] font-bold uppercase tracking-wider text-[#475569]">
              {isLockActive ? 'KİLİTLİ HAS KURU' : 'CANLI HAS KURU'}
            </div>
            <div className="text-sm font-extrabold text-[#0F172A]">
              Alış: {formatPrice(activeHasBuy, 2)} ₺ • Satış:{' '}
              <span className="text-[#16A34A]">{formatPrice(activeHasSell, 2)} ₺</span>
            </div>
          </div>

          {isLockActive ? (
            <div className="flex items-center gap-2.5 pl-3 border-l border-[#E2E8F0]">
              <div className="text-center min-w-[66px]">
                <div
                  className={`text-xl font-black tabular-nums leading-none ${
                    remainingSec <= 15 ? 'text-[#DC2626]' : 'text-[#16A34A]'
                  }`}
                >
                  {remainingSec} sn
                </div>
                <div className="w-16 h-1.5 bg-white rounded-full overflow-hidden mt-1 border border-[#E2E8F0]">
                  <div
                    className={`h-full transition-all duration-200 ${
                      remainingSec <= 15 ? 'bg-[#DC2626]' : 'bg-[#16A34A]'
                    }`}
                    style={{ width: `${lockProgressPct}%` }}
                  />
                </div>
              </div>
              <button
                type="button"
                onClick={handleUnlockRate}
                className="p-2 rounded-xl bg-white hover:bg-slate-50 border border-[#E2E8F0] text-[#475569] hover:text-[#0F172A]"
                title="Kur kilidini kaldır"
              >
                <Unlock className="w-4 h-4" />
              </button>
            </div>
          ) : (
            <button
              type="button"
              disabled={locking}
              onClick={handleLockRate}
              className="inline-flex items-center gap-2 px-4 py-2.5 rounded-xl bg-[#0F172A] hover:bg-slate-800 text-white text-xs font-bold shadow-sm transition"
            >
              <Lock className="w-3.5 h-3.5 text-amber-400" />
              <span>{locking ? 'Kilitleniyor...' : 'Kuru 60 sn Kilitle'}</span>
            </button>
          )}
        </div>
      </div>

      {/* Süre Doldu Uyarısı */}
      {rateLock && remainingSec === 0 && (
        <div className="bg-amber-50 border border-amber-200 rounded-xl px-4 py-3 flex items-center justify-between gap-3 text-xs font-semibold text-amber-900">
          <div className="flex items-center gap-2">
            <Clock className="w-4 h-4 text-amber-700" />
            <span>
              60 saniyelik kur kilidinin süresi doldu; fiyatlar tekrar canlı akışa döndü. Pazarlığa devam etmek için kuru yeniden kilitleyebilirsiniz.
            </span>
          </div>
          <button
            type="button"
            onClick={handleLockRate}
            className="px-3 py-1.5 rounded-lg bg-amber-600 text-white font-bold shrink-0"
          >
            Tekrar Kilitle (60 sn)
          </button>
        </div>
      )}

      {/* ANA 2 SÜTUNLU TEZGAH DÜZENİ */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-5">
        {/* SOL SÜTUN (7/12): SATILAN ÜRÜN + HURDA ALTIN BOZUMU */}
        <div className="lg:col-span-7 space-y-5">
          {/* 1. Satılan Ürün Bilgileri */}
          <section className="bg-white rounded-2xl border border-[#E2E8F0] p-5 shadow-sm space-y-4">
            <div className="flex flex-wrap items-center justify-between gap-2 pb-3 border-b border-[#E2E8F0]">
              <h2 className="text-base font-extrabold text-[#0F172A]">
                1. Satılan Ürün &amp; Pazarlık Bilgileri
              </h2>
              <span className="text-xs font-bold text-amber-700 bg-amber-50 border border-amber-200 px-2.5 py-0.5 rounded-full tabular-nums">
                Saf Has: {formatPrice(calc.pureGoldSold, 3)} gr
              </span>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3.5">
              <div>
                <label className="block text-xs font-bold text-[#475569] mb-1">
                  Müşteri Adı / Cari
                </label>
                <input
                  type="text"
                  value={customerName}
                  onChange={(e) => setCustomerName(e.target.value)}
                  className="w-full px-3.5 py-2 bg-[#F8FAFC] border border-[#E2E8F0] rounded-xl text-sm font-semibold text-[#0F172A] focus:outline-none focus:border-amber-500"
                />
              </div>

              <div>
                <label className="block text-xs font-bold text-[#475569] mb-1">
                  Bilsoft Stok Kartından Seç (Opsiyonel)
                </label>
                <select
                  value={selectedStockCode}
                  onChange={(e) => handleSelectStock(e.target.value)}
                  className="w-full px-3.5 py-2 bg-[#F8FAFC] border border-[#E2E8F0] rounded-xl text-sm font-semibold text-[#0F172A] focus:outline-none focus:border-amber-500"
                >
                  <option value="">-- Manuel Ürün Girişi --</option>
                  {stocks.map((st) => (
                    <option key={`${st.id}-${st.kod}`} value={String(st.id)}>
                      {st.ad} ({st.kod})
                    </option>
                  ))}
                </select>
              </div>

              <div className="sm:col-span-2">
                <label className="block text-xs font-bold text-[#475569] mb-1">
                  Ürün Açıklaması
                </label>
                <input
                  type="text"
                  value={productName}
                  onChange={(e) => setProductName(e.target.value)}
                  className="w-full px-3.5 py-2 bg-[#F8FAFC] border border-[#E2E8F0] rounded-xl text-sm font-semibold text-[#0F172A] focus:outline-none focus:border-amber-500"
                />
              </div>

              <div>
                <label className="block text-xs font-bold text-[#475569] mb-1">
                  Ağırlık (Gram)
                </label>
                <input
                  type="number"
                  step="0.01"
                  min="0"
                  value={grams}
                  onChange={(e) => setGrams(e.target.value)}
                  className="w-full px-3.5 py-2 bg-white border border-[#E2E8F0] rounded-xl text-sm font-bold text-[#0F172A] tabular-nums focus:outline-none focus:border-amber-500"
                />
              </div>

              <div>
                <label className="block text-xs font-bold text-[#475569] mb-1">
                  Ayar / Milyem
                </label>
                <select
                  value={purityMilyem}
                  onChange={(e) => setPurityMilyem(Number(e.target.value))}
                  className="w-full px-3.5 py-2 bg-white border border-[#E2E8F0] rounded-xl text-sm font-bold text-[#0F172A] focus:outline-none focus:border-amber-500"
                >
                  {PURITY_OPTIONS.map((opt) => (
                    <option key={opt.milyem} value={opt.milyem}>
                      {opt.label}
                    </option>
                  ))}
                </select>
              </div>

              <div>
                <label className="block text-xs font-bold text-[#475569] mb-1">
                  İşçilik Tutarı (₺)
                </label>
                <input
                  type="number"
                  step="50"
                  min="0"
                  value={laborFeeTl}
                  onChange={(e) => setLaborFeeTl(e.target.value)}
                  className="w-full px-3.5 py-2 bg-white border border-[#E2E8F0] rounded-xl text-sm font-bold text-[#0F172A] tabular-nums focus:outline-none focus:border-amber-500"
                />
              </div>

              <div>
                <label className="block text-xs font-bold text-[#475569] mb-1">
                  Pazarlık İskontosu (₺)
                </label>
                <input
                  type="number"
                  step="50"
                  min="0"
                  value={discountTl}
                  onChange={(e) => setDiscountTl(e.target.value)}
                  className="w-full px-3.5 py-2 bg-white border border-[#E2E8F0] rounded-xl text-sm font-bold text-[#DC2626] tabular-nums focus:outline-none focus:border-amber-500"
                />
              </div>
            </div>
          </section>

          {/* 2. Müşterinin Getirdiği Hurda Altın Bozumu (Takas) */}
          <section className="bg-white rounded-2xl border border-[#E2E8F0] p-5 shadow-sm space-y-4">
            <div className="flex flex-wrap items-center justify-between gap-2 pb-3 border-b border-[#E2E8F0]">
              <div>
                <h2 className="text-base font-extrabold text-[#0F172A]">
                  2. Müşteri Hurda Altın Bozumu (Takas)
                </h2>
                <p className="text-xs text-[#475569]">
                  22 ayar (0.916), 18 ayar (0.750) veya 14 ayar (0.585) hurda altınları milyemle otomatik mahsup eder.
                </p>
              </div>
              <button
                type="button"
                onClick={addScrapLine}
                className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl bg-[#F8FAFC] hover:bg-slate-100 border border-[#E2E8F0] text-xs font-bold text-[#0F172A] transition"
              >
                <Plus className="w-3.5 h-3.5" />
                <span>Hurda Satırı Ekle</span>
              </button>
            </div>

            {scrapLines.length === 0 ? (
              <p className="text-xs text-[#475569] py-2">
                Hurda altın takası yok. Müşteri hurda getirdiyse yukarıdan satır ekleyebilirsiniz.
              </p>
            ) : (
              <div className="space-y-2.5">
                {scrapLines.map((line) => {
                  const lineHas = (Number(line.grams) || 0) * (Number(line.milyem) || 0);
                  const lineTl = lineHas * activeHasBuy;
                  return (
                    <div
                      key={line.id}
                      className="grid grid-cols-12 gap-2.5 items-center bg-[#F8FAFC] p-3 rounded-xl border border-[#E2E8F0]"
                    >
                      <div className="col-span-12 sm:col-span-4">
                        <label className="block text-[10px] font-bold uppercase text-[#475569] mb-0.5">
                          Hurda Ayarı (Milyem)
                        </label>
                        <select
                          value={line.milyem}
                          onChange={(e) => {
                            const m = Number(e.target.value);
                            const opt = PURITY_OPTIONS.find((o) => o.milyem === m);
                            updateScrapLine(line.id, {
                              milyem: m,
                              label: opt ? `${opt.label.split(' ')[0]} Ayar Hurda` : 'Hurda Altın',
                            });
                          }}
                          className="w-full px-2.5 py-1.5 bg-white border border-[#E2E8F0] rounded-lg text-xs font-bold text-[#0F172A]"
                        >
                          {PURITY_OPTIONS.map((opt) => (
                            <option key={opt.milyem} value={opt.milyem}>
                              {opt.label}
                            </option>
                          ))}
                        </select>
                      </div>

                      <div className="col-span-5 sm:col-span-3">
                        <label className="block text-[10px] font-bold uppercase text-[#475569] mb-0.5">
                          Hurda Gram
                        </label>
                        <input
                          type="number"
                          step="0.01"
                          min="0"
                          value={line.grams}
                          onChange={(e) =>
                            updateScrapLine(line.id, { grams: e.target.value })
                          }
                          className="w-full px-2.5 py-1.5 bg-white border border-[#E2E8F0] rounded-lg text-xs font-bold text-[#0F172A] tabular-nums"
                        />
                      </div>

                      <div className="col-span-5 sm:col-span-4 text-right tabular-nums">
                        <div className="text-[11px] font-semibold text-[#475569]">
                          {formatPrice(lineHas, 3)} gr Has
                        </div>
                        <div className="text-sm font-extrabold text-[#16A34A]">
                          -{formatPrice(lineTl, 2)} ₺
                        </div>
                      </div>

                      <div className="col-span-2 sm:col-span-1 flex justify-end">
                        <button
                          type="button"
                          onClick={() => removeScrapLine(line.id)}
                          className="p-1.5 rounded-lg text-[#475569] hover:text-[#DC2626] hover:bg-red-50 transition"
                          title="Satırı sil"
                        >
                          <Trash2 className="w-4 h-4" />
                        </button>
                      </div>
                    </div>
                  );
                })}
              </div>
            )}
          </section>
        </div>

        {/* SAĞ SÜTUN (5/12): ÖDEME TİPİ, ZARARINA SATIŞ ENGELİ & ONAY */}
        <div className="lg:col-span-5 space-y-5">
          {/* 3. Ödeme Tipi & POS Komisyonu */}
          <section className="bg-white rounded-2xl border border-[#E2E8F0] p-5 shadow-sm space-y-4">
            <h2 className="text-base font-extrabold text-[#0F172A] pb-3 border-b border-[#E2E8F0]">
              3. Ödeme Tipi &amp; Güvenlik Eşiği
            </h2>

            <div className="grid grid-cols-2 gap-2">
              {PAYMENT_OPTIONS.map((opt) => {
                const Icon = opt.icon;
                const active = paymentMethod === opt.id;
                return (
                  <button
                    key={opt.id}
                    type="button"
                    onClick={() => handlePaymentSelect(opt)}
                    className={`flex items-center gap-2 p-3 rounded-xl border text-left text-xs font-bold transition ${
                      active
                        ? 'bg-[#0F172A] text-white border-[#0F172A] shadow-sm'
                        : 'bg-[#F8FAFC] text-[#475569] border-[#E2E8F0] hover:text-[#0F172A]'
                    }`}
                  >
                    <Icon className={`w-4 h-4 shrink-0 ${active ? 'text-amber-400' : ''}`} />
                    <span className="truncate">{opt.label}</span>
                  </button>
                );
              })}
            </div>

            <div className="grid grid-cols-2 gap-3 pt-1">
              <div>
                <label className="block text-[11px] font-bold text-[#475569] mb-1">
                  POS Banka Komisyonu (%)
                </label>
                <input
                  type="number"
                  step="0.1"
                  min="0"
                  max="20"
                  disabled={!paymentMethod.startsWith('KART')}
                  value={posCommissionPercent}
                  onChange={(e) => setPosCommissionPercent(e.target.value)}
                  className="w-full px-3 py-2 bg-[#F8FAFC] border border-[#E2E8F0] rounded-xl text-xs font-bold text-[#0F172A] tabular-nums disabled:opacity-50"
                />
              </div>

              <div>
                <label className="block text-[11px] font-bold text-[#475569] mb-1">
                  Minimum Kâr Marjı Eşiği (%)
                </label>
                <input
                  type="number"
                  step="0.5"
                  min="0"
                  max="30"
                  value={minMarginPercent}
                  onChange={(e) => setMinMarginPercent(e.target.value)}
                  className="w-full px-3 py-2 bg-[#F8FAFC] border border-[#E2E8F0] rounded-xl text-xs font-bold text-[#0F172A] tabular-nums"
                />
              </div>
            </div>
          </section>

          {/* 4. Canlı Maliyet, Zararına Satış Engeli ve Bilsoft Onay Kartı */}
          <section className="bg-white rounded-2xl border border-[#E2E8F0] p-5 shadow-sm space-y-4">
            <h2 className="text-base font-extrabold text-[#0F172A]">
              İşlem Özeti &amp; Marj Kontrolü
            </h2>

            <div className="space-y-2.5 text-sm tabular-nums">
              <div className="flex justify-between text-[#475569]">
                <span>Saf Altın Maliyeti ({formatPrice(calc.pureGoldSold, 3)} gr Has)</span>
                <span className="font-bold text-[#0F172A]">
                  {formatPrice(calc.productGoldCostTl, 2)} ₺
                </span>
              </div>

              <div className="flex justify-between text-[#475569]">
                <span>Ürün Brüt Satış Fiyatı (İşçilik − İskonto)</span>
                <span className="font-bold text-[#0F172A]">
                  {formatPrice(calc.grossSalePriceTl, 2)} ₺
                </span>
              </div>

              {calc.scrapDeductionTl > 0 && (
                <div className="flex justify-between text-[#16A34A]">
                  <span>
                    Hurda Takas Mahsubu ({formatPrice(calc.scrapPureHasGrams, 3)} gr Has)
                  </span>
                  <span className="font-bold">
                    -{formatPrice(calc.scrapDeductionTl, 2)} ₺
                  </span>
                </div>
              )}

              {calc.posCommissionTl > 0 && (
                <div className="flex justify-between text-[#DC2626]">
                  <span>POS Banka Komisyon Kesintisi (%{calc.commPct})</span>
                  <span className="font-bold">
                    -{formatPrice(calc.posCommissionTl, 2)} ₺
                  </span>
                </div>
              )}

              <div className="flex justify-between pt-2.5 border-t border-[#E2E8F0] text-xs text-[#475569]">
                <span>Minimum Güvenli Satış Tabanı (%{minMarginPercent} marj)</span>
                <span className="font-bold text-[#0F172A]">
                  {formatPrice(calc.minimumAllowedSaleTl, 2)} ₺
                </span>
              </div>

              <div className="flex justify-between items-baseline pt-3 border-t border-[#E2E8F0]">
                <span className="font-extrabold text-[#0F172A]">
                  Müşteriden Net Tahsilat
                </span>
                <span className="text-2xl font-black text-[#0F172A]">
                  {formatPrice(calc.netCollectibleTl, 2)} ₺
                </span>
              </div>

              <div className="flex justify-between items-center bg-[#F8FAFC] px-3.5 py-2.5 rounded-xl border border-[#E2E8F0] text-xs">
                <span className="font-bold text-[#475569]">Tahmini Net İşlem Kârı</span>
                <span
                  className={`font-extrabold ${
                    calc.netProfitTl >= 0 ? 'text-[#16A34A]' : 'text-[#DC2626]'
                  }`}
                >
                  {calc.netProfitTl >= 0 ? '+' : ''}
                  {formatPrice(calc.netProfitTl, 2)} ₺ (
                  {calc.netProfitHasGrams >= 0 ? '+' : ''}
                  {formatPrice(calc.netProfitHasGrams, 3)} gr Has)
                </span>
              </div>
            </div>

            {/* ZARARINA SATIŞ ENGELİ UYARISI */}
            {calc.isBelowMinMargin && (
              <div className="bg-red-50 border-2 border-red-300 rounded-xl p-4 space-y-1.5">
                <div className="flex items-center gap-2 text-[#DC2626] font-extrabold text-sm">
                  <ShieldAlert className="w-5 h-5 shrink-0" />
                  <span>ZARARINA SATIŞ ENGELİ DEVREDE!</span>
                </div>
                <p className="text-xs text-red-900 leading-relaxed">
                  POS komisyonu düşüldükten sonraki net satış tutarı (
                  <strong className="tabular-nums">
                    {formatPrice(calc.effectiveNetRevenueTl, 2)} ₺
                  </strong>
                  ), belirlenen minimum %{minMarginPercent} marjlı taban fiyatın (
                  <strong className="tabular-nums">
                    {formatPrice(calc.minimumAllowedSaleTl, 2)} ₺
                  </strong>
                  ){' '}
                  <strong className="tabular-nums">
                    {formatPrice(calc.shortageTl, 2)} ₺
                  </strong>{' '}
                  altında! Satışı onaylamak için iskontoyu azaltın veya işçiliği artırın.
                </p>
              </div>
            )}

            {errorMsg && (
              <div className="bg-red-50 border border-red-200 rounded-xl p-3 text-xs font-semibold text-[#DC2626]">
                {errorMsg}
              </div>
            )}

            {/* ONAY VE BİLSOFT'A İŞLE BUTONU */}
            <button
              type="button"
              disabled={submitting || calc.isBelowMinMargin || (Number(grams) || 0) <= 0}
              onClick={handleCheckout}
              className={`w-full py-3.5 px-4 rounded-xl text-sm font-extrabold flex items-center justify-center gap-2 shadow-sm transition ${
                calc.isBelowMinMargin
                  ? 'bg-red-100 text-red-400 border border-red-200 cursor-not-allowed'
                  : 'bg-[#16A34A] hover:bg-green-700 text-white disabled:opacity-50'
              }`}
            >
              <Send className="w-4 h-4" />
              <span>
                {submitting
                  ? 'Bilsoft Faturası Oluşturuluyor...'
                  : calc.isBelowMinMargin
                  ? 'Satış Engellendi (Minimum Marj Altı)'
                  : "Satışı Onayla ve Bilsoft'a İşle"}
              </span>
            </button>

            {/* Başarılı Fatura Fişi */}
            {checkoutResult?.success && (
              <div className="bg-green-50 border border-green-200 rounded-xl p-4 space-y-2">
                <div className="flex items-center gap-2 text-[#16A34A] font-extrabold text-sm">
                  <CheckCircle2 className="w-5 h-5" />
                  <span>Fatura İşlendi: {checkoutResult.evrakNo}</span>
                </div>
                <p className="text-xs text-[#0F172A]">{checkoutResult.message}</p>
                <div className="flex items-center justify-between pt-2 border-t border-green-200 text-xs">
                  <span className="font-semibold text-[#475569] tabular-nums">
                    Net Kâr: +{formatPrice(checkoutResult.netProfitHasGrams, 3)} gr Has
                  </span>
                  <button
                    type="button"
                    onClick={onNavigateToAnalysis}
                    className="inline-flex items-center gap-1 font-bold text-[#16A34A] hover:underline"
                  >
                    <Scale className="w-3.5 h-3.5" />
                    <span>Has Kâr/Zarar Ekranında Gör</span>
                    <ArrowRight className="w-3.5 h-3.5" />
                  </button>
                </div>
              </div>
            )}
          </section>
        </div>
      </div>
    </div>
  );
}
