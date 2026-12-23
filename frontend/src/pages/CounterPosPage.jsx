import React, { useCallback, useEffect, useMemo, useState } from 'react';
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
  Coins,
  Gem,
  Minus,
  ShoppingBag,
  ArrowDownLeft,
  ArrowLeftRight,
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

// Mod A — Sarrafiye ve Hazır Kurlu Ürünler (Standart Darphane Has Karşılıkları)
const SARRAFIYE_PRODUCTS = [
  {
    rateCode: 'CEYREK_YENI',
    shortLabel: 'Çeyrek Altın',
    name: 'Çeyrek Altın (Yeni)',
    mintHasGrams: 1.603, // 1,75 gr × 0,916
    grossGrams: 1.75,
    milyem: 0.916,
    defaultMinMargin: '1.0',
  },
  {
    rateCode: 'YARIM_YENI',
    shortLabel: 'Yarım Altın',
    name: 'Yarım Altın (Yeni)',
    mintHasGrams: 3.206, // 3,50 gr × 0,916
    grossGrams: 3.5,
    milyem: 0.916,
    defaultMinMargin: '1.0',
  },
  {
    rateCode: 'TAM_YENI',
    shortLabel: 'Tam Ziynet',
    name: 'Tam Ziynet (Yeni)',
    mintHasGrams: 6.412, // 7,00 gr × 0,916
    grossGrams: 7.0,
    milyem: 0.916,
    defaultMinMargin: '1.0',
  },
  {
    rateCode: 'CUMHURIYET',
    shortLabel: 'Cumhuriyet (Ata)',
    name: 'Cumhuriyet (Ata)',
    mintHasGrams: 6.61, // 7,216 gr × 0,916
    grossGrams: 7.216,
    milyem: 0.916,
    defaultMinMargin: '1.0',
  },
  {
    rateCode: 'GREMSE',
    shortLabel: 'Gremse',
    name: 'Gremse',
    mintHasGrams: 16.03, // 17,50 gr × 0,916
    grossGrams: 17.5,
    milyem: 0.916,
    defaultMinMargin: '1.0',
  },
  {
    rateCode: 'GRAM_ALTIN',
    shortLabel: '24 Ayar Gram Altın',
    name: '24 Ayar Gram Altın',
    mintHasGrams: 0.995, // 1,00 gr × 0,995
    grossGrams: 1.0,
    milyem: 0.995,
    defaultMinMargin: '0.5',
  },
];

// Müşteri Hurda / Sarrafiye Bozumu (Vitrin Alış Fiyatı ile)
const SCRAP_SARRAFIYE_OPTIONS = [
  { rateCode: 'CEYREK_ESKI', label: 'Çeyrek Altın (Eski)', mintHasGrams: 1.603 },
  { rateCode: 'CEYREK_YENI', label: 'Çeyrek Altın (Yeni)', mintHasGrams: 1.603 },
  { rateCode: 'YARIM_ESKI', label: 'Yarım Altın (Eski)', mintHasGrams: 3.206 },
  { rateCode: 'YARIM_YENI', label: 'Yarım Altın (Yeni)', mintHasGrams: 3.206 },
  { rateCode: 'TAM_ESKI', label: 'Tam Ziynet (Eski)', mintHasGrams: 6.412 },
  { rateCode: 'TAM_YENI', label: 'Tam Ziynet (Yeni)', mintHasGrams: 6.412 },
  { rateCode: 'CUMHURIYET', label: 'Cumhuriyet (Ata)', mintHasGrams: 6.61 },
  { rateCode: 'GREMSE', label: 'Gremse', mintHasGrams: 16.03 },
  { rateCode: 'GRAM_ALTIN', label: '24 Ayar Gram Altın', mintHasGrams: 0.995 },
];

const PAYMENT_OPTIONS = [
  { id: 'NAKIT', label: 'Nakit', defaultCommission: 0, icon: Banknote },
  { id: 'HAVALE', label: 'Havale / EFT', defaultCommission: 0, icon: Building2 },
  { id: 'KART_TEK', label: 'Kart Tek Çekim POS', defaultCommission: 2.5, icon: CreditCard },
  { id: 'KART_TAKSIT', label: 'Kart Taksitli POS', defaultCommission: 5.5, icon: CreditCard },
];

const TRANSACTION_MODES = [
  {
    id: 'Satis',
    label: 'Satış',
    subtitle: 'Müşteri yeni ürün alır (TZG- Satış)',
    icon: ShoppingBag,
    activeClass:
      'bg-[#023E8A] text-white border-[#023E8A] shadow-[0_8px_20px_rgba(2,62,138,0.24)]',
    accentColor: '#023E8A',
  },
  {
    id: 'SadeceBozum',
    label: 'Sadece Bozum (Müşteriden Alış)',
    subtitle: 'Ürün satışı olmadan nakit/havale bozum (BZM- Alış)',
    icon: ArrowDownLeft,
    activeClass:
      'bg-[#F48220] text-white border-[#F48220] shadow-[0_8px_20px_rgba(244,130,32,0.28)]',
    accentColor: '#F48220',
  },
  {
    id: 'Takas',
    label: 'Takas (Satış + Bozum)',
    subtitle: 'Yeni ürün satışı (TZG-) + eski altın alımı (BZM-)',
    icon: ArrowLeftRight,
    activeClass:
      'bg-[#007D8C] text-white border-[#007D8C] shadow-[0_8px_20px_rgba(0,125,140,0.26)]',
    accentColor: '#007D8C',
  },
];

function parseLocaleDecimal(val) {
  if (val === null || val === undefined) return 0;
  const normalized = String(val).trim().replace(',', '.');
  if (normalized === '' || normalized === '.' || normalized === '-') return 0;
  const num = Number(normalized);
  return Number.isFinite(num) ? num : 0;
}

function detectStockProfile(stock) {
  const text = `${stock?.kod || ''} ${stock?.ad || ''} ${stock?.grup || ''}`.toLocaleLowerCase('tr-TR');

  if (text.includes('çeyrek') || text.includes('ceyrek')) {
    return { mode: 'SARRAFIYE', product: SARRAFIYE_PRODUCTS[0] };
  }
  if (text.includes('yarım') || text.includes('yarim')) {
    return { mode: 'SARRAFIYE', product: SARRAFIYE_PRODUCTS[1] };
  }
  if (text.includes('gremse')) {
    return { mode: 'SARRAFIYE', product: SARRAFIYE_PRODUCTS[4] };
  }
  if (text.includes('cumhuriyet') || text.includes('ata')) {
    return { mode: 'SARRAFIYE', product: SARRAFIYE_PRODUCTS[3] };
  }
  if (text.includes('tam') || text.includes('ziynet') || text.includes('teklik')) {
    return { mode: 'SARRAFIYE', product: SARRAFIYE_PRODUCTS[2] };
  }
  if (text.includes('kym-24gr') || text.includes('gram altın') || text.includes('külçe') || text.includes('kulce')) {
    return { mode: 'SARRAFIYE', product: SARRAFIYE_PRODUCTS[5] };
  }

  // Mod B — Terazili ve İşçilikli Takı
  let detectedMilyem = Number(stock?.milyem) || 0.916;
  let defaultGrams = Number(stock?.gramAgirlik) > 0 ? Number(stock.gramAgirlik) : 10;

  if (text.includes('22') || text.includes('bilezik')) {
    detectedMilyem = 0.916;
    if (!stock?.gramAgirlik || Number(stock.gramAgirlik) <= 1) defaultGrams = 20;
  } else if (text.includes('18')) {
    detectedMilyem = 0.75;
    if (!stock?.gramAgirlik || Number(stock.gramAgirlik) <= 1) defaultGrams = 12;
  } else if (text.includes('14')) {
    detectedMilyem = 0.585;
    if (!stock?.gramAgirlik || Number(stock.gramAgirlik) <= 1) defaultGrams = 4.5;
  } else if (text.includes('8 ayar')) {
    detectedMilyem = 0.333;
  }

  return {
    mode: 'GRAM',
    milyem: detectedMilyem,
    grams: defaultGrams,
    defaultLaborTl: 0,
    defaultMinMargin: '2.0',
  };
}

export default function CounterPosPage({ rates, onNavigateToAnalysis }) {
  const [stocks, setStocks] = useState([]);
  const [rateLock, setRateLock] = useState(null);
  const [remainingSec, setRemainingSec] = useState(0);
  const [locking, setLocking] = useState(false);

  // Üst İşlem Tipi: 'Satis' | 'SadeceBozum' | 'Takas'
  const [transactionType, setTransactionType] = useState('Satis');

  // Satış Modu: 'SARRAFIYE' (Mod A) | 'GRAM' (Mod B)
  const [saleMode, setSaleMode] = useState('SARRAFIYE');
  const [selectedRateCode, setSelectedRateCode] = useState('CEYREK_YENI');
  const [quantity, setQuantity] = useState('1');

  // Satılan Ürün Bilgileri
  const [customerName, setCustomerName] = useState('Perakende Müşteri');
  const [selectedStockId, setSelectedStockId] = useState('');
  const [selectedV5StockId, setSelectedV5StockId] = useState(null);
  const [selectedStockCode, setSelectedStockCode] = useState('');
  const [selectedStockVariantId, setSelectedStockVariantId] = useState(null);
  const [selectedStockSubUnitId, setSelectedStockSubUnitId] = useState(null);
  const [productName, setProductName] = useState('Çeyrek Altın (Yeni)');

  // Mod B — Terazili ve İşçilikli Takı Alanları
  const [grams, setGrams] = useState('20');
  const [purityMilyem, setPurityMilyem] = useState(0.916);
  const [laborFeeTl, setLaborFeeTl] = useState('0');

  // Ortak Pazarlık & Güvenlik
  const [discountTl, setDiscountTl] = useState('0');
  const [minMarginPercent, setMinMarginPercent] = useState('1.0');
  const [allowBelowMargin, setAllowBelowMargin] = useState(false);

  // Müşteri Hurda Altın Bozumu (Takas) Satırları — Terazi ('GRAM') veya Adet Sarrafiye ('SARRAFIYE')
  const [scrapLines, setScrapLines] = useState([]);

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

  // Ürün, gramaj, işçilik, iskonto veya mod değişince eşik altı onay kutusu sıfırlansın
  useEffect(() => {
    setAllowBelowMargin(false);
  }, [
    transactionType,
    saleMode,
    selectedStockId,
    selectedRateCode,
    productName,
    quantity,
    grams,
    purityMilyem,
    laborFeeTl,
    discountTl,
    minMarginPercent,
    paymentMethod,
  ]);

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

  const ratesByCode = useMemo(() => {
    const map = {};
    for (const r of rates) {
      map[r.code] = r;
    }
    return map;
  }, [rates]);

  const { jewelryStocks, otherStocks } = useMemo(() => {
    const kym = [];
    const other = [];
    for (const st of stocks) {
      if ((st.kod || '').toUpperCase().startsWith('KYM-')) {
        kym.push(st);
      } else {
        other.push(st);
      }
    }
    return { jewelryStocks: kym, otherStocks: other };
  }, [stocks]);

  const isLockActive = Boolean(rateLock && remainingSec > 0);

  // Kilit aktifse kilitli Vitrin/Has kurunu, değilse canlı Vitrin/Has kurunu döndür
  const getEffectiveRate = useCallback(
    (code) => {
      if (isLockActive && rateLock?.lockedItems) {
        const lockedEntry =
          rateLock.lockedItems[code] ||
          rateLock.lockedItems[code?.toUpperCase()];
        if (lockedEntry) {
          return {
            buy: Number(lockedEntry.buy),
            sell: Number(lockedEntry.sell),
            decimalPlaces: lockedEntry.decimalPlaces ?? 2,
          };
        }
      }

      const live = ratesByCode[code];
      if (live) {
        return {
          buy: Number(live.finalBuy),
          sell: Number(live.finalSell),
          decimalPlaces: live.decimalPlaces ?? 2,
        };
      }

      if (code === 'HAS' && isLockActive && rateLock) {
        return {
          buy: Number(rateLock.hasBuy),
          sell: Number(rateLock.hasSell),
          decimalPlaces: 2,
        };
      }

      return { buy: 0, sell: 0, decimalPlaces: 2 };
    },
    [isLockActive, rateLock, ratesByCode]
  );

  const hasRate = getEffectiveRate('HAS');
  const activeHasBuy = hasRate.buy || 6079;
  const activeHasSell = hasRate.sell || 6133;

  const activeSarrafiyeSpec = useMemo(
    () =>
      SARRAFIYE_PRODUCTS.find((p) => p.rateCode === selectedRateCode) ||
      SARRAFIYE_PRODUCTS[0],
    [selectedRateCode]
  );

  const activeSarrafiyeRate = getEffectiveRate(activeSarrafiyeSpec.rateCode);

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

  const handleTransactionTypeChange = (nextType) => {
    setTransactionType(nextType);
    setCheckoutResult(null);
    setErrorMsg('');

    if (nextType === 'SadeceBozum') {
      // Satılan ürün alanlarını tamamen sıfırla (arka planda kesinlikle satış eklenmesin)
      setSelectedStockId('');
      setSelectedV5StockId(null);
      setSelectedStockCode('');
      setSelectedStockVariantId(null);
      setSelectedStockSubUnitId(null);
      setDiscountTl('0');
      setLaborFeeTl('0');
      if (paymentMethod.startsWith('KART')) {
        setPaymentMethod('NAKIT');
        setPosCommissionPercent('0');
      }
      // Bozum kartı hemen dolu ve kullanıma hazır açılsın
      setScrapLines((prev) =>
        prev.length > 0
          ? prev
          : [
              {
                id: Date.now() + Math.random(),
                scrapMode: 'SARRAFIYE',
                label: 'Çeyrek Altın (Eski)',
                grams: '0',
                milyem: 0.916,
                rateCode: 'CEYREK_ESKI',
                quantity: '1',
              },
            ]
      );
    } else if (nextType === 'Takas') {
      setScrapLines((prev) =>
        prev.length > 0
          ? prev
          : [
              {
                id: Date.now() + Math.random(),
                scrapMode: 'GRAM',
                label: '22 Ayar Hurda',
                grams: '5',
                milyem: 0.916,
                rateCode: 'CEYREK_ESKI',
                quantity: '1',
              },
            ]
      );
    }
  };

  const handleSwitchMode = (nextMode) => {
    setSaleMode(nextMode);
    setSelectedStockId('');
    setSelectedV5StockId(null);
    setSelectedStockCode('');
    setSelectedStockVariantId(null);
    setSelectedStockSubUnitId(null);
    setDiscountTl('0');
    setCheckoutResult(null);

    if (nextMode === 'SARRAFIYE') {
      const spec = activeSarrafiyeSpec;
      setProductName(spec.name);
      setQuantity('1');
      setMinMarginPercent(spec.defaultMinMargin);
    } else {
      setProductName('22 Ayar Adana Burma Bilezik');
      setGrams('20');
      setPurityMilyem(0.916);
      setLaborFeeTl('0');
      setMinMarginPercent('2.0');
    }
  };

  const handleSelectSarrafiyePreset = (spec) => {
    setSaleMode('SARRAFIYE');
    setSelectedRateCode(spec.rateCode);
    setProductName(spec.name);
    setMinMarginPercent(spec.defaultMinMargin);
    setDiscountTl('0');

    // İlgili KYM-* Bilsoft stoğunu varsa otomatik eşle
    const matchingStock = jewelryStocks.find((s) => {
      const profile = detectStockProfile(s);
      return profile.mode === 'SARRAFIYE' && profile.product?.rateCode === spec.rateCode;
    });
    if (matchingStock) {
      setSelectedStockId(String(matchingStock.id));
      setSelectedV5StockId(matchingStock.stockId > 0 ? matchingStock.stockId : null);
      setSelectedStockCode(matchingStock.kod);
      setSelectedStockVariantId(matchingStock.stockVariantId > 0 ? matchingStock.stockVariantId : null);
      setSelectedStockSubUnitId(matchingStock.stockSubUnitId > 0 ? matchingStock.stockSubUnitId : null);
    } else {
      setSelectedStockId('');
      setSelectedV5StockId(null);
      setSelectedStockCode('');
      setSelectedStockVariantId(null);
      setSelectedStockSubUnitId(null);
    }
  };

  const handleSelectStock = (stockId) => {
    setSelectedStockId(stockId);
    const found = stocks.find((s) => String(s.id) === String(stockId));
    if (!found) {
      setSelectedV5StockId(null);
      setSelectedStockCode('');
      setSelectedStockVariantId(null);
      setSelectedStockSubUnitId(null);
      return;
    }

    setSelectedV5StockId(found.stockId > 0 ? found.stockId : null);
    setSelectedStockCode(found.kod || '');
    setSelectedStockVariantId(found.stockVariantId > 0 ? found.stockVariantId : null);
    setSelectedStockSubUnitId(found.stockSubUnitId > 0 ? found.stockSubUnitId : null);
    setProductName(found.ad);
    setDiscountTl('0');
    setCheckoutResult(null);

    const profile = detectStockProfile(found);
    if (profile.mode === 'SARRAFIYE' && profile.product) {
      setSaleMode('SARRAFIYE');
      setSelectedRateCode(profile.product.rateCode);
      setQuantity('1');
      setMinMarginPercent(profile.product.defaultMinMargin);
    } else {
      setSaleMode('GRAM');
      setGrams(String(profile.grams));
      setPurityMilyem(profile.milyem);
      setLaborFeeTl(String(profile.defaultLaborTl ?? 0));
      setMinMarginPercent(profile.defaultMinMargin ?? '2.0');
    }
  };

  const handlePaymentSelect = (opt) => {
    setPaymentMethod(opt.id);
    setPosCommissionPercent(String(opt.defaultCommission));
  };

  const addGramScrapLine = () => {
    setScrapLines((prev) => [
      ...prev,
      {
        id: Date.now() + Math.random(),
        scrapMode: 'GRAM',
        label: '22 Ayar Hurda',
        grams: '5',
        milyem: 0.916,
        rateCode: 'CEYREK_ESKI',
        quantity: '1',
      },
    ]);
  };

  const addSarrafiyeScrapLine = () => {
    setScrapLines((prev) => [
      ...prev,
      {
        id: Date.now() + Math.random(),
        scrapMode: 'SARRAFIYE',
        label: 'Çeyrek Altın (Eski)',
        grams: '0',
        milyem: 0.916,
        rateCode: 'CEYREK_ESKI',
        quantity: '1',
      },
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

  const isSadeceBozum = transactionType === 'SadeceBozum';
  const isTakas = transactionType === 'Takas';
  const isSatisOnly = transactionType === 'Satis';

  // Canlı / Kilitli Hesaplama Özeti
  const calc = useMemo(() => {
    const discount = Math.max(0, parseLocaleDecimal(discountTl));
    const minMargin = Math.max(0, parseLocaleDecimal(minMarginPercent));
    const laborNum = Math.max(0, parseLocaleDecimal(laborFeeTl));

    let pureGoldSold = 0;
    let productGoldCostTl = 0;
    let grossSalePriceTl = 0;
    let unitSalePriceTl = 0;
    let isValidProduct = false;

    if (!isSadeceBozum) {
      if (saleMode === 'SARRAFIYE') {
        const qty = Math.max(0, parseLocaleDecimal(quantity));
        isValidProduct = qty > 0;
        unitSalePriceTl = activeSarrafiyeRate.sell || 0;
        pureGoldSold = qty * activeSarrafiyeSpec.mintHasGrams;
        productGoldCostTl = pureGoldSold * activeHasSell;
        grossSalePriceTl = Math.max(0, qty * unitSalePriceTl - discount);
      } else {
        const gr = Math.max(0, parseLocaleDecimal(grams));
        const milyem = Number(purityMilyem) || 0.916;
        isValidProduct = gr > 0;
        pureGoldSold = gr * milyem;
        productGoldCostTl = pureGoldSold * activeHasSell;
        grossSalePriceTl = Math.max(0, productGoldCostTl + laborNum - discount);
      }
    }

    // Hurda / Sarrafiye Bozumu Hesabı (yalnızca SadeceBozum ve Takas modlarında)
    let scrapPureHasGrams = 0;
    let scrapDeductionTl = 0;
    let validScrapCount = 0;

    if (isSadeceBozum || isTakas) {
      for (const line of scrapLines) {
        if (line.scrapMode === 'SARRAFIYE') {
          const sq = Math.max(0, parseLocaleDecimal(line.quantity));
          if (sq <= 0) continue;
          const opt =
            SCRAP_SARRAFIYE_OPTIONS.find((o) => o.rateCode === line.rateCode) ||
            SCRAP_SARRAFIYE_OPTIONS[0];
          const r = getEffectiveRate(opt.rateCode);
          scrapPureHasGrams += sq * opt.mintHasGrams;
          scrapDeductionTl += sq * (r.buy || 0);
          validScrapCount += 1;
        } else {
          const sg = Math.max(0, parseLocaleDecimal(line.grams));
          const sm = Number(line.milyem) || 0;
          if (sg <= 0 || sm <= 0) continue;
          const lineHas = sg * sm;
          scrapPureHasGrams += lineHas;
          scrapDeductionTl += lineHas * activeHasBuy;
          validScrapCount += 1;
        }
      }
    }

    const hasValidScrap = validScrapCount > 0 && scrapDeductionTl > 0;

    let netCollectibleTl = 0;
    let netPayableToCustomerTl = 0;
    if (isSadeceBozum) {
      netPayableToCustomerTl = scrapDeductionTl;
    } else {
      const diff = grossSalePriceTl - scrapDeductionTl;
      if (diff >= 0) {
        netCollectibleTl = diff;
      } else {
        netPayableToCustomerTl = Math.abs(diff);
      }
    }

    const commPct =
      !isSadeceBozum && netCollectibleTl > 0 && paymentMethod.startsWith('KART')
        ? Math.max(0, parseLocaleDecimal(posCommissionPercent))
        : 0;
    const posCommissionTl = netCollectibleTl * (commPct / 100);
    const effectiveNetRevenueTl = grossSalePriceTl - posCommissionTl;
    const minimumAllowedSaleTl = isSadeceBozum
      ? 0
      : productGoldCostTl * (1 + minMargin / 100);

    const isBelowMinMargin =
      !isSadeceBozum &&
      isValidProduct &&
      effectiveNetRevenueTl + 0.0001 < minimumAllowedSaleTl;
    const shortageTl = isSadeceBozum
      ? 0
      : Math.max(0, minimumAllowedSaleTl - effectiveNetRevenueTl);
    const netProfitTl = isSadeceBozum ? 0 : effectiveNetRevenueTl - productGoldCostTl;
    const netProfitHasGrams =
      !isSadeceBozum && activeHasSell > 0 ? netProfitTl / activeHasSell : 0;

    const blockedByGuard = isBelowMinMargin && !allowBelowMargin;
    const isZeroLaborZeroProfit =
      !isSadeceBozum &&
      saleMode === 'GRAM' &&
      laborNum === 0 &&
      Math.abs(netProfitTl) < 0.01;

    const canSubmit = isSadeceBozum
      ? hasValidScrap
      : isTakas
      ? isValidProduct && hasValidScrap && !blockedByGuard
      : isValidProduct && !blockedByGuard;

    return {
      isValidProduct,
      hasValidScrap,
      validScrapCount,
      canSubmit,
      blockedByGuard,
      isZeroLaborZeroProfit,
      minMargin,
      unitSalePriceTl,
      pureGoldSold,
      productGoldCostTl,
      grossSalePriceTl,
      scrapPureHasGrams,
      scrapDeductionTl,
      netCollectibleTl,
      netPayableToCustomerTl,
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
    isSadeceBozum,
    isTakas,
    saleMode,
    quantity,
    activeSarrafiyeSpec,
    activeSarrafiyeRate,
    grams,
    purityMilyem,
    laborFeeTl,
    discountTl,
    minMarginPercent,
    allowBelowMargin,
    paymentMethod,
    posCommissionPercent,
    scrapLines,
    activeHasSell,
    activeHasBuy,
    getEffectiveRate,
  ]);

  const handleCheckout = async () => {
    if (!calc.canSubmit) return;
    setSubmitting(true);
    setErrorMsg('');
    setCheckoutResult(null);

    try {
      const normalizedScrapLines =
        isSadeceBozum || isTakas
          ? scrapLines
              .filter((l) =>
                l.scrapMode === 'SARRAFIYE'
                  ? parseLocaleDecimal(l.quantity) > 0
                  : parseLocaleDecimal(l.grams) > 0
              )
              .map((l) => ({
                scrapMode: l.scrapMode,
                label: l.label,
                rateCode: l.scrapMode === 'SARRAFIYE' ? l.rateCode : null,
                quantity: l.scrapMode === 'SARRAFIYE' ? parseLocaleDecimal(l.quantity) : 1,
                grams: l.scrapMode === 'GRAM' ? parseLocaleDecimal(l.grams) : 0,
                milyem: Number(l.milyem) || 0.916,
              }))
          : [];

      const payload = isSadeceBozum
        ? {
            lockId: isLockActive ? rateLock.lockId : null,
            transactionType: 'SadeceBozum',
            saleMode: 'GRAM',
            rateCode: null,
            quantity: 0,
            customerName: customerName.trim() || 'Perakende Müşteri',
            productName: '',
            productCode: null,
            stockId: null,
            stockVariantId: null,
            stockSubUnitId: null,
            grams: 0,
            purityMilyem: 0,
            laborFeeTl: 0,
            discountTl: 0,
            minMarginPercent: 0,
            allowBelowMargin: false,
            paymentMethod: paymentMethod === 'HAVALE' ? 'HAVALE' : 'NAKIT',
            posCommissionPercent: 0,
            scrapLines: normalizedScrapLines,
          }
        : {
            lockId: isLockActive ? rateLock.lockId : null,
            transactionType,
            saleMode,
            rateCode: saleMode === 'SARRAFIYE' ? activeSarrafiyeSpec.rateCode : null,
            quantity: saleMode === 'SARRAFIYE' ? parseLocaleDecimal(quantity) || 1 : 1,
            customerName: customerName.trim() || 'Perakende Müşteri',
            productName: productName.trim() || 'Kuyumcu Satış Ürünü',
            productCode: selectedStockCode || null,
            stockId: selectedV5StockId > 0 ? selectedV5StockId : null,
            stockVariantId: selectedStockVariantId > 0 ? selectedStockVariantId : null,
            stockSubUnitId: selectedStockSubUnitId > 0 ? selectedStockSubUnitId : null,
            grams:
              saleMode === 'SARRAFIYE'
                ? (parseLocaleDecimal(quantity) || 1) * activeSarrafiyeSpec.grossGrams
                : parseLocaleDecimal(grams),
            purityMilyem:
              saleMode === 'SARRAFIYE'
                ? activeSarrafiyeSpec.milyem
                : Number(purityMilyem) || 0.916,
            laborFeeTl: saleMode === 'SARRAFIYE' ? 0 : parseLocaleDecimal(laborFeeTl),
            discountTl: parseLocaleDecimal(discountTl),
            minMarginPercent: calc.minMargin,
            allowBelowMargin: Boolean(allowBelowMargin),
            paymentMethod:
              calc.netPayableToCustomerTl > 0 && paymentMethod.startsWith('KART')
                ? 'NAKIT'
                : paymentMethod,
            posCommissionPercent: calc.commPct,
            scrapLines: normalizedScrapLines,
          };

      const res = await api.checkoutPos(payload);
      setCheckoutResult(res);
      if (res?.success) {
        setRateLock(null);
        setRemainingSec(0);
        setAllowBelowMargin(false);
      } else if (res?.message) {
        setErrorMsg(res.message);
      } else {
        setErrorMsg('İşlem Bilsoft V5 tarafında onaylanmadı.');
      }
    } catch (err) {
      setErrorMsg(
        err?.message ||
          err?.error?.message ||
          'İşlem tamamlanamadı. Lütfen alanları ve Bilsoft V5 bağlantısını kontrol edin.'
      );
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
            <h1 className="text-2xl font-extrabold tracking-tight text-[#010109]">
              60 Saniye Kur Kilitli Tezgah POS Ekranı
            </h1>
            <span className="inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full text-[11px] font-bold bg-[#ECFCF2] text-[#116130] border border-[#1EA853]/30">
              <Sparkles className="w-3 h-3" />
              Vitrin Kuru ile Birebir Senkron
            </span>
          </div>
          <p className="text-sm text-[#616371] mt-0.5">
            Sarrafiye ürünlerinde doğrudan Vitrin satış kuruyla adet bazlı, bilezik/takılarda terazi gramajı ve işçilikle satış yapın.
          </p>
        </div>

        {/* 60 Saniye Kur Kilidi Kontrol Kartı */}
        <div
          className={`flex items-center gap-3 px-4 py-3 rounded-2xl border shadow-[0_4px_16px_rgba(2,62,138,0.08)] transition ${
            isLockActive
              ? remainingSec <= 15
                ? 'bg-[#FFEFC7] border-[#FFA41B]'
                : 'bg-[#ECFCF2] border-[#1EA853]/40'
              : 'bg-white border-[#E4E4E7]'
          }`}
        >
          <div className="tabular-nums">
            <div className="text-[11px] font-bold uppercase tracking-wider text-[#616371] flex items-center gap-1.5">
              <span>{isLockActive ? 'KİLİTLİ KURLAR (60 SN)' : 'CANLI VİTRİN KURLARI'}</span>
            </div>
            <div className="text-xs sm:text-sm font-extrabold text-[#010109]">
              Has: {formatPrice(activeHasBuy, 2)} /{' '}
              <span className="text-[#178541]">{formatPrice(activeHasSell, 2)} ₺</span>
              {!isSadeceBozum && saleMode === 'SARRAFIYE' && activeSarrafiyeRate.sell > 0 && (
                <span className="ml-2 pl-2 border-l border-[#E4E4E7] text-[#023E8A]">
                  {activeSarrafiyeSpec.shortLabel}:{' '}
                  {formatPrice(activeSarrafiyeRate.sell, activeSarrafiyeRate.decimalPlaces)} ₺
                </span>
              )}
            </div>
          </div>

          {isLockActive ? (
            <div className="flex items-center gap-2.5 pl-3 border-l border-[#E4E4E7]">
              <div className="text-center min-w-[66px]">
                <div
                  className={`text-xl font-black tabular-nums leading-none ${
                    remainingSec <= 15 ? 'text-[#B91228]' : 'text-[#178541]'
                  }`}
                >
                  {remainingSec} sn
                </div>
                <div className="w-16 h-1.5 bg-white rounded-full overflow-hidden mt-1 border border-[#E4E4E7]">
                  <div
                    className={`h-full transition-all duration-200 ${
                      remainingSec <= 15 ? 'bg-[#E73A41]' : 'bg-[#1EA853]'
                    }`}
                    style={{ width: `${lockProgressPct}%` }}
                  />
                </div>
              </div>
              <button
                type="button"
                onClick={handleUnlockRate}
                className="p-2 rounded-xl bg-white hover:bg-[#F3F3F4] border border-[#E4E4E7] text-[#616371] hover:text-[#010109]"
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
              className="inline-flex items-center gap-2 px-4 py-2.5 rounded-xl bg-[#023E8A] hover:bg-[#023374] text-white text-xs font-bold shadow-sm transition"
            >
              <Lock className="w-3.5 h-3.5 text-[#FFD583]" />
              <span>{locking ? 'Kilitleniyor...' : 'Kuru 60 sn Kilitle'}</span>
            </button>
          )}
        </div>
      </div>

      {/* Süre Doldu Uyarısı */}
      {rateLock && remainingSec === 0 && (
        <div className="bg-[#FFEFC7] border border-[#FFA41B]/50 rounded-xl px-4 py-3 flex items-center justify-between gap-3 text-xs font-semibold text-[#A95308]">
          <div className="flex items-center gap-2">
            <Clock className="w-4 h-4 text-[#E16F0B]" />
            <span>
              60 saniyelik kur kilidinin süresi doldu; Has ve Sarrafiye fiyatları tekrar canlı akışa döndü.
            </span>
          </div>
          <button
            type="button"
            onClick={handleLockRate}
            className="px-3 py-1.5 rounded-lg bg-[#F48220] hover:bg-[#E16F0B] text-white font-bold shrink-0"
          >
            Tekrar Kilitle (60 sn)
          </button>
        </div>
      )}

      {/* ÜST İŞLEM TİPİ SEÇİCİ (3 NET BÜYÜK SEGMENTED KART: SATIŞ / SADECE BOZUM / TAKAS) */}
      <div className="bs-card p-2.5">
        <div className="grid grid-cols-1 md:grid-cols-3 gap-2.5">
          {TRANSACTION_MODES.map((mode) => {
            const Icon = mode.icon;
            const active = transactionType === mode.id;
            return (
              <button
                key={mode.id}
                type="button"
                onClick={() => handleTransactionTypeChange(mode.id)}
                className={`flex items-center gap-3.5 px-4 py-4 rounded-xl border text-left transition-all ${
                  active
                    ? mode.activeClass
                    : 'bg-[#F3F3F4]/70 text-[#010109] border-[#E4E4E7]/80 hover:bg-white hover:border-[#B0D2FE] hover:-translate-y-[1px]'
                }`}
              >
                <div
                  className={`w-11 h-11 rounded-xl flex items-center justify-center shrink-0 ${
                    active
                      ? 'bg-white/15 text-white'
                      : 'bg-white border border-[#E4E4E7]'
                  }`}
                  style={!active ? { color: mode.accentColor } : undefined}
                >
                  <Icon className="w-5 h-5" />
                </div>
                <div className="min-w-0">
                  <div className="text-sm font-extrabold leading-tight">
                    {mode.label}
                  </div>
                  <div
                    className={`text-[11px] font-medium mt-1 leading-snug ${
                      active ? 'text-white/85' : 'text-[#616371]'
                    }`}
                  >
                    {mode.subtitle}
                  </div>
                </div>
              </button>
            );
          })}
        </div>
      </div>

      {/* ANA 2 SÜTUNLU TEZGAH DÜZENİ */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-5 items-start">
        {/* SOL SÜTUN (7/12): SATILAN ÜRÜN VE/VEYA BOZUM KALEMLERİ */}
        <div className="lg:col-span-7 space-y-5">
          {/* 1. Satılan Ürün Bilgileri (SadeceBozum modunda tamamen gizlenir) */}
          {!isSadeceBozum && (
          <section className="bs-card p-5 space-y-4">
            <div className="flex flex-wrap items-center justify-between gap-3 pb-3 border-b border-[#E4E4E7]">
              <h2 className="text-base font-extrabold text-[#010109]">
                1. Satılan Ürün &amp; Pazarlık Bilgileri
              </h2>

              {/* Satış Modu Seçici (Mod A / Mod B) */}
              <div className="inline-flex items-center bg-[#F3F3F4] p-1 rounded-xl border border-[#E4E4E7]">
                <button
                  type="button"
                  onClick={() => handleSwitchMode('SARRAFIYE')}
                  className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-bold transition ${
                    saleMode === 'SARRAFIYE'
                      ? 'bg-[#023E8A] text-white shadow-sm'
                      : 'text-[#616371] hover:text-[#023E8A]'
                  }`}
                >
                  <Coins className={`w-3.5 h-3.5 ${saleMode === 'SARRAFIYE' ? 'text-[#FFD583]' : 'text-[#F48220]'}`} />
                  <span>Sarrafiye / Hazır Kur</span>
                </button>
                <button
                  type="button"
                  onClick={() => handleSwitchMode('GRAM')}
                  className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-bold transition ${
                    saleMode === 'GRAM'
                      ? 'bg-[#023E8A] text-white shadow-sm'
                      : 'text-[#616371] hover:text-[#023E8A]'
                  }`}
                >
                  <Gem className={`w-3.5 h-3.5 ${saleMode === 'GRAM' ? 'text-[#FFD583]' : 'text-[#007D8C]'}`} />
                  <span>Terazili / İşçilikli Takı</span>
                </button>
              </div>
            </div>

            {/* Müşteri & Bilsoft Stok Kartı */}
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3.5">
              <div>
                <label className="block text-xs font-bold text-[#494D5F] mb-1">
                  Müşteri Adı / Cari
                </label>
                <input
                  type="text"
                  value={customerName}
                  onChange={(e) => setCustomerName(e.target.value)}
                  className="w-full px-3.5 py-2 bg-[#F3F3F4]/70 border border-[#E4E4E7] rounded-xl text-sm font-semibold text-[#010109] focus:outline-none focus:bg-white focus:border-[#023E8A]"
                />
              </div>

              <div>
                <label className="block text-xs font-bold text-[#494D5F] mb-1">
                  Bilsoft Stok Kartından Seç (Modu Otomatik Algılar)
                </label>
                <select
                  value={selectedStockId}
                  onChange={(e) => handleSelectStock(e.target.value)}
                  className="w-full px-3.5 py-2 bg-[#F3F3F4]/70 border border-[#E4E4E7] rounded-xl text-sm font-semibold text-[#010109] focus:outline-none focus:bg-white focus:border-[#023E8A]"
                >
                  <option value="">-- Hızlı Seçim / Manuel Ürün --</option>
                  {jewelryStocks.length > 0 && (
                    <optgroup label="Kuyumcu Stok Kartları (KYM)">
                      {jewelryStocks.map((st) => (
                        <option key={`${st.id}-${st.kod}`} value={String(st.id)}>
                          {st.ad} ({st.kod})
                        </option>
                      ))}
                    </optgroup>
                  )}
                  {otherStocks.length > 0 && (
                    <optgroup label="Diğer Bilsoft Stokları">
                      {otherStocks.map((st) => (
                        <option key={`${st.id}-${st.kod}`} value={String(st.id)}>
                          {st.ad} ({st.kod})
                        </option>
                      ))}
                    </optgroup>
                  )}
                </select>
              </div>
            </div>

            {/* MOD A: SARRAFİYE VE HAZIR KURLU ÜRÜNLER */}
            {saleMode === 'SARRAFIYE' ? (
              <div className="space-y-4 pt-1">
                <div>
                  <label className="block text-xs font-bold text-[#494D5F] mb-2">
                    Sarrafiye / Hazır Kurlu Ürün Seçimi (Vitrin Canlı Satış Fiyatı)
                  </label>
                  <div className="grid grid-cols-2 sm:grid-cols-3 gap-2">
                    {SARRAFIYE_PRODUCTS.map((spec) => {
                      const r = getEffectiveRate(spec.rateCode);
                      const active = selectedRateCode === spec.rateCode;
                      return (
                        <button
                          key={spec.rateCode}
                          type="button"
                          onClick={() => handleSelectSarrafiyePreset(spec)}
                          className={`p-3 rounded-xl border text-left transition ${
                            active
                              ? 'bg-[#E5F0FF] border-[#023E8A] shadow-sm'
                              : 'bg-[#F3F3F4]/70 border-[#E4E4E7] hover:bg-white hover:border-[#7CB4FD]'
                          }`}
                        >
                          <div className="text-xs font-extrabold text-[#010109] truncate">
                            {spec.shortLabel}
                          </div>
                          <div className="text-sm font-black text-[#178541] tabular-nums mt-0.5">
                            {formatPrice(r.sell, r.decimalPlaces)} ₺
                          </div>
                          <div className="text-[10px] font-semibold text-[#616371] tabular-nums">
                            {formatPrice(spec.mintHasGrams, 3)} gr Has
                          </div>
                        </button>
                      );
                    })}
                  </div>
                </div>

                {/* Mod A'da Sadece Adet + Pazarlık İskontosu + Vitrin Birim Fiyat Özeti */}
                <div className="grid grid-cols-1 sm:grid-cols-3 gap-3.5 bg-[#F3F3F4] p-4 rounded-xl border border-[#E4E4E7]">
                  <div>
                    <label className="block text-xs font-bold text-[#494D5F] mb-1">
                      Adet
                    </label>
                    <div className="flex items-center gap-1.5">
                      <button
                        type="button"
                        onClick={() =>
                          setQuantity((prev) =>
                            String(Math.max(1, (Number(prev) || 1) - 1))
                          )
                        }
                        className="p-2 rounded-xl bg-white border border-[#E4E4E7] text-[#010109] hover:bg-[#E5F0FF]"
                        aria-label="Adet azalt"
                      >
                        <Minus className="w-4 h-4" />
                      </button>
                      <input
                        type="number"
                        step="1"
                        min="1"
                        value={quantity}
                        onChange={(e) => setQuantity(e.target.value)}
                        className="w-full text-center px-3 py-2 bg-white border border-[#E4E4E7] rounded-xl text-base font-extrabold text-[#010109] tabular-nums focus:outline-none focus:border-[#023E8A]"
                      />
                      <button
                        type="button"
                        onClick={() =>
                          setQuantity((prev) => String((Number(prev) || 0) + 1))
                        }
                        className="p-2 rounded-xl bg-white border border-[#E4E4E7] text-[#010109] hover:bg-[#E5F0FF]"
                        aria-label="Adet artır"
                      >
                        <Plus className="w-4 h-4" />
                      </button>
                    </div>
                  </div>

                  <div>
                    <label className="block text-xs font-bold text-[#494D5F] mb-1">
                      Pazarlık İskontosu (₺)
                    </label>
                    <input
                      type="number"
                      step="10"
                      min="0"
                      value={discountTl}
                      onChange={(e) => setDiscountTl(e.target.value)}
                      className="w-full px-3.5 py-2 bg-white border border-[#E4E4E7] rounded-xl text-base font-bold text-[#B91228] tabular-nums focus:outline-none focus:border-[#023E8A]"
                    />
                  </div>

                  <div className="flex flex-col justify-center sm:text-right tabular-nums">
                    <span className="text-[11px] font-bold uppercase text-[#616371]">
                      {isLockActive ? 'Kilitli Vitrin Satış' : 'Canlı Vitrin Satış'}
                    </span>
                    <span className="text-lg font-black text-[#023E8A]">
                      {formatPrice(
                        activeSarrafiyeRate.sell,
                        activeSarrafiyeRate.decimalPlaces
                      )}{' '}
                      ₺ / adet
                    </span>
                    <span className="text-[11px] font-semibold text-[#007D8C]">
                      Darphane Has: {formatPrice(calc.pureGoldSold, 3)} gr
                    </span>
                  </div>
                </div>
              </div>
            ) : (
              /* MOD B: TERAZİLİ VE İŞÇİLİKLİ TAKILAR */
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3.5 pt-1">
                <div className="sm:col-span-2">
                  <div className="flex items-center justify-between mb-1">
                    <label className="block text-xs font-bold text-[#494D5F]">
                      Takı / Bilezik Açıklaması
                    </label>
                    <span className="text-[11px] font-bold text-[#007D8C] bg-[#CBF1F3]/70 border border-[#007D8C]/25 px-2 py-0.5 rounded-full tabular-nums">
                      Saf Has: {formatPrice(calc.pureGoldSold, 3)} gr
                    </span>
                  </div>
                  <input
                    type="text"
                    value={productName}
                    onChange={(e) => setProductName(e.target.value)}
                    className="w-full px-3.5 py-2 bg-[#F3F3F4]/70 border border-[#E4E4E7] rounded-xl text-sm font-semibold text-[#010109] focus:outline-none focus:bg-white focus:border-[#023E8A]"
                  />
                </div>

                <div>
                  <label className="block text-xs font-bold text-[#494D5F] mb-1">
                    Terazi Gramajı (gr)
                  </label>
                  <input
                    type="number"
                    step="0.01"
                    min="0"
                    value={grams}
                    onChange={(e) => setGrams(e.target.value)}
                    className="w-full px-3.5 py-2 bg-white border border-[#E4E4E7] rounded-xl text-sm font-bold text-[#010109] tabular-nums focus:outline-none focus:border-[#023E8A]"
                  />
                </div>

                <div>
                  <label className="block text-xs font-bold text-[#494D5F] mb-1">
                    Ayar / Milyem
                  </label>
                  <select
                    value={purityMilyem}
                    onChange={(e) => setPurityMilyem(Number(e.target.value))}
                    className="w-full px-3.5 py-2 bg-white border border-[#E4E4E7] rounded-xl text-sm font-bold text-[#010109] focus:outline-none focus:border-[#023E8A]"
                  >
                    {PURITY_OPTIONS.map((opt) => (
                      <option key={opt.milyem} value={opt.milyem}>
                        {opt.label}
                      </option>
                    ))}
                  </select>
                </div>

                <div>
                  <label className="block text-xs font-bold text-[#494D5F] mb-1">
                    İşçilik Tutarı (₺)
                  </label>
                  <input
                    type="number"
                    step="50"
                    min="0"
                    value={laborFeeTl}
                    onChange={(e) => setLaborFeeTl(e.target.value)}
                    placeholder="0"
                    className="w-full px-3.5 py-2 bg-white border border-[#E4E4E7] rounded-xl text-sm font-bold text-[#010109] tabular-nums focus:outline-none focus:border-[#023E8A]"
                  />
                </div>

                <div>
                  <label className="block text-xs font-bold text-[#494D5F] mb-1">
                    Pazarlık İskontosu (₺)
                  </label>
                  <input
                    type="number"
                    step="50"
                    min="0"
                    value={discountTl}
                    onChange={(e) => setDiscountTl(e.target.value)}
                    className="w-full px-3.5 py-2 bg-white border border-[#E4E4E7] rounded-xl text-sm font-bold text-[#B91228] tabular-nums focus:outline-none focus:border-[#023E8A]"
                  />
                </div>
              </div>
            )}
          </section>
          )}

          {/* Satış Modunda Opsiyonel Takas/Bozum Hatırlatıcısı */}
          {isSatisOnly && (
            <div className="bg-white rounded-2xl border border-dashed border-[#E4E4E7] px-5 py-4 flex flex-wrap items-center justify-between gap-3">
              <div className="text-xs text-[#616371]">
                <span className="font-bold text-[#010109]">Hurda veya eski altın bozumu var mı?</span>{' '}
                Müşteri yeni ürünle birlikte eski altınını da veriyorsa{' '}
                <strong className="text-[#007D8C]">Takas</strong> moduna geçebilirsiniz.
              </div>
              <button
                type="button"
                onClick={() => handleTransactionTypeChange('Takas')}
                className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl bg-[#CBF1F3]/60 hover:bg-[#CBF1F3] border border-[#007D8C]/25 text-xs font-bold text-[#007D8C] transition shrink-0"
              >
                <ArrowLeftRight className="w-3.5 h-3.5" />
                <span>Takas Moduna Geç</span>
              </button>
            </div>
          )}

          {/* 2. Müşteriden Alınan Hurda & Sarrafiye Bozumu (SadeceBozum ve Takas modlarında aktif) */}
          {(isSadeceBozum || isTakas) && (
          <section
            className={`bs-card p-5 space-y-4 ${
              isSadeceBozum ? '!border-[#F48220]/50' : ''
            }`}
          >
            <div className="flex flex-wrap items-center justify-between gap-2 pb-3 border-b border-[#E4E4E7]">
              <div>
                <h2 className="text-base font-extrabold text-[#010109]">
                  {isSadeceBozum
                    ? 'Müşteriden Alınan Hurda & Sarrafiye Bozumu'
                    : '2. Müşteriden Alınan Hurda & Sarrafiye Bozumu (Takas)'}
                </h2>
                <p className="text-xs text-[#616371]">
                  {isSadeceBozum
                    ? 'Ürün satışı olmadan birden fazla terazi hurdası veya eski/yeni sarrafiye ekleyip nakit/havale bozum alın.'
                    : 'Terazi hurdasını milyemle Has Alış kurundan, eski Çeyrek/Yarım/Tam altını doğrudan Vitrin Alış fiyatından düşün.'}
                </p>
              </div>
              <div className="flex flex-wrap items-center gap-2">
                <button
                  type="button"
                  onClick={addGramScrapLine}
                  className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl bg-[#E5F0FF] hover:bg-[#B0D2FE]/60 border border-[#B0D2FE] text-xs font-bold text-[#023E8A] transition"
                >
                  <Plus className="w-3.5 h-3.5 text-[#023E8A]" />
                  <span>Terazi Hurdası</span>
                </button>
                <button
                  type="button"
                  onClick={addSarrafiyeScrapLine}
                  className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-xl bg-[#FFF4D8] hover:bg-[#FEE2AB] border border-[#FFD583] text-xs font-bold text-[#A95308] transition"
                >
                  <Plus className="w-3.5 h-3.5 text-[#E16F0B]" />
                  <span>Adet Sarrafiye Bozumu</span>
                </button>
              </div>
            </div>

            {/* SadeceBozum modunda Müşteri Adı / Cari doğrudan bu kartta yer alır */}
            {isSadeceBozum && (
              <div className="bg-[#FFF4D8]/70 border border-[#FFD583] rounded-xl p-3.5 flex flex-col sm:flex-row sm:items-center gap-3">
                <div className="flex-1">
                  <label className="block text-xs font-bold text-[#494D5F] mb-1">
                    Müşteri Adı / Cari (Bozum Alış Faturası)
                  </label>
                  <input
                    type="text"
                    value={customerName}
                    onChange={(e) => setCustomerName(e.target.value)}
                    placeholder="Örn: Ahmet Yılmaz"
                    className="w-full px-3.5 py-2 bg-white border border-[#E4E4E7] rounded-xl text-sm font-semibold text-[#010109] focus:outline-none focus:border-[#F48220]"
                  />
                </div>
                <div className="sm:text-right tabular-nums shrink-0">
                  <div className="text-[11px] font-bold uppercase text-[#A95308]">
                    Kasaya Giren Saf Has
                  </div>
                  <div className="text-lg font-black text-[#E16F0B]">
                    +{formatPrice(calc.scrapPureHasGrams, 3)} gr
                  </div>
                </div>
              </div>
            )}

            {scrapLines.length === 0 ? (
              <div className="text-xs text-[#616371] bg-[#F3F3F4] border border-dashed border-[#E4E4E7] rounded-xl p-4 text-center">
                Müşterinin getirdiği hurda veya eski sarrafiye takası yok. Eklemek için yukarıdan{' '}
                <strong className="text-[#023E8A]">+ Terazi Hurdası</strong> veya{' '}
                <strong className="text-[#A95308]">+ Adet Sarrafiye Bozumu</strong> seçin.
              </div>
            ) : (
              <div className="space-y-2.5">
                {scrapLines.map((line) => {
                  const isScrapSarrafiye = line.scrapMode === 'SARRAFIYE';
                  let lineHas = 0;
                  let lineTl = 0;
                  let rateSubtitle = '';

                  if (isScrapSarrafiye) {
                    const opt =
                      SCRAP_SARRAFIYE_OPTIONS.find((o) => o.rateCode === line.rateCode) ||
                      SCRAP_SARRAFIYE_OPTIONS[0];
                    const r = getEffectiveRate(opt.rateCode);
                    const qty = Math.max(0, Number(line.quantity) || 0);
                    lineHas = qty * opt.mintHasGrams;
                    lineTl = qty * (r.buy || 0);
                    rateSubtitle = `Vitrin Alış: ${formatPrice(r.buy, r.decimalPlaces)} ₺`;
                  } else {
                    lineHas = (Number(line.grams) || 0) * (Number(line.milyem) || 0);
                    lineTl = lineHas * activeHasBuy;
                    rateSubtitle = `${formatPrice(lineHas, 3)} gr Has`;
                  }

                  return (
                    <div
                      key={line.id}
                      className="bg-[#F3F3F4] p-3 rounded-xl border border-[#E4E4E7] space-y-2.5"
                    >
                      <div className="flex items-center justify-between gap-2">
                        <div className="inline-flex items-center bg-white p-0.5 rounded-lg border border-[#E4E4E7] text-[11px] font-bold">
                          <button
                            type="button"
                            onClick={() =>
                              updateScrapLine(line.id, {
                                scrapMode: 'GRAM',
                                label: '22 Ayar Hurda',
                                milyem: 0.916,
                                grams: Number(line.grams) > 0 ? line.grams : '5',
                              })
                            }
                            className={`px-2.5 py-1 rounded-md transition ${
                              !isScrapSarrafiye
                                ? 'bg-[#023E8A] text-white'
                                : 'text-[#616371] hover:text-[#023E8A]'
                            }`}
                          >
                            Terazi Hurdası
                          </button>
                          <button
                            type="button"
                            onClick={() =>
                              updateScrapLine(line.id, {
                                scrapMode: 'SARRAFIYE',
                                rateCode: line.rateCode || 'CEYREK_ESKI',
                                label: 'Çeyrek Altın (Eski)',
                                quantity: Number(line.quantity) > 0 ? line.quantity : '1',
                              })
                            }
                            className={`px-2.5 py-1 rounded-md transition ${
                              isScrapSarrafiye
                                ? 'bg-[#F48220] text-white'
                                : 'text-[#616371] hover:text-[#E16F0B]'
                            }`}
                          >
                            Adet Sarrafiye Bozumu
                          </button>
                        </div>

                        <button
                          type="button"
                          onClick={() => removeScrapLine(line.id)}
                          className="p-1.5 rounded-lg text-[#616371] hover:text-[#B91228] hover:bg-[#F8D9DF] transition"
                          title="Satırı sil"
                        >
                          <Trash2 className="w-4 h-4" />
                        </button>
                      </div>

                      <div className="grid grid-cols-12 gap-2.5 items-center">
                        {isScrapSarrafiye ? (
                          <>
                            <div className="col-span-12 sm:col-span-5">
                              <label className="block text-[10px] font-bold uppercase text-[#616371] mb-0.5">
                                Bozdurulan Sarrafiye
                              </label>
                              <select
                                value={line.rateCode}
                                onChange={(e) => {
                                  const code = e.target.value;
                                  const opt = SCRAP_SARRAFIYE_OPTIONS.find(
                                    (o) => o.rateCode === code
                                  );
                                  updateScrapLine(line.id, {
                                    rateCode: code,
                                    label: opt?.label || 'Sarrafiye Bozum',
                                  });
                                }}
                                className="w-full px-2.5 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-bold text-[#010109]"
                              >
                                {SCRAP_SARRAFIYE_OPTIONS.map((opt) => {
                                  const r = getEffectiveRate(opt.rateCode);
                                  return (
                                    <option key={opt.rateCode} value={opt.rateCode}>
                                      {opt.label} ({formatPrice(r.buy, r.decimalPlaces)} ₺)
                                    </option>
                                  );
                                })}
                              </select>
                            </div>

                            <div className="col-span-5 sm:col-span-3">
                              <label className="block text-[10px] font-bold uppercase text-[#616371] mb-0.5">
                                Adet
                              </label>
                              <input
                                type="number"
                                step="1"
                                min="1"
                                value={line.quantity}
                                onChange={(e) =>
                                  updateScrapLine(line.id, { quantity: e.target.value })
                                }
                                className="w-full px-2.5 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-bold text-[#010109] tabular-nums"
                              />
                            </div>
                          </>
                        ) : (
                          <>
                            <div className="col-span-12 sm:col-span-5">
                              <label className="block text-[10px] font-bold uppercase text-[#616371] mb-0.5">
                                Hurda Ayarı (Milyem)
                              </label>
                              <select
                                value={line.milyem}
                                onChange={(e) => {
                                  const m = Number(e.target.value);
                                  const opt = PURITY_OPTIONS.find((o) => o.milyem === m);
                                  updateScrapLine(line.id, {
                                    milyem: m,
                                    label: opt
                                      ? `${opt.label.split(' ')[0]} Ayar Hurda`
                                      : 'Hurda Altın',
                                  });
                                }}
                                className="w-full px-2.5 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-bold text-[#010109]"
                              >
                                {PURITY_OPTIONS.map((opt) => (
                                  <option key={opt.milyem} value={opt.milyem}>
                                    {opt.label}
                                  </option>
                                ))}
                              </select>
                            </div>

                            <div className="col-span-5 sm:col-span-3">
                              <label className="block text-[10px] font-bold uppercase text-[#616371] mb-0.5">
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
                                className="w-full px-2.5 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-bold text-[#010109] tabular-nums"
                              />
                            </div>
                          </>
                        )}

                        <div className="col-span-7 sm:col-span-4 text-right tabular-nums">
                          <div className="text-[11px] font-semibold text-[#616371]">
                            {rateSubtitle}
                          </div>
                          <div
                            className={`text-sm font-extrabold ${
                              isSadeceBozum ? 'text-[#E16F0B]' : 'text-[#178541]'
                            }`}
                          >
                            {isSadeceBozum ? '' : '-'}
                            {formatPrice(lineTl, 2)} ₺
                          </div>
                        </div>
                      </div>
                    </div>
                  );
                })}
              </div>
            )}
          </section>
          )}
        </div>

        {/* SAĞ SÜTUN (5/12): YAPIŞKAN ÖDEME, GRADIENT TOPLAM KARTI & ONAY */}
        <div className="lg:col-span-5 lg:sticky lg:top-24 space-y-5">
          {/* 3. Ödeme Tipi & POS Komisyonu */}
          <section className="bs-card p-5 space-y-4">
            <h2 className="text-base font-extrabold text-[#010109] pb-3 border-b border-[#E4E4E7]">
              {isSadeceBozum
                ? 'Müşteriye Ödeme Yöntemi'
                : calc.netPayableToCustomerTl > 0
                ? '3. Fark Ödeme Yöntemi & Güvenlik Eşiği'
                : '3. Ödeme Tipi & Güvenlik Eşiği'}
            </h2>

            <div className="grid grid-cols-2 gap-2">
              {PAYMENT_OPTIONS.filter((opt) =>
                isSadeceBozum || calc.netPayableToCustomerTl > 0
                  ? !opt.id.startsWith('KART')
                  : true
              ).map((opt) => {
                const Icon = opt.icon;
                const active =
                  (isSadeceBozum || calc.netPayableToCustomerTl > 0) &&
                  paymentMethod.startsWith('KART')
                    ? opt.id === 'NAKIT'
                    : paymentMethod === opt.id;
                return (
                  <button
                    key={opt.id}
                    type="button"
                    onClick={() => handlePaymentSelect(opt)}
                    className={`flex items-center gap-2 p-3 rounded-xl border text-left text-xs font-bold transition ${
                      active
                        ? isSadeceBozum
                          ? 'bg-[#F48220] text-white border-[#F48220] shadow-sm'
                          : 'bg-[#023E8A] text-white border-[#023E8A] shadow-sm'
                        : 'bg-[#F3F3F4] text-[#494D5F] border-[#E4E4E7] hover:text-[#023E8A]'
                    }`}
                  >
                    <Icon
                      className={`w-4 h-4 shrink-0 ${
                        active ? (isSadeceBozum ? 'text-white' : 'text-[#FFD583]') : ''
                      }`}
                    />
                    <span className="truncate">{opt.label}</span>
                  </button>
                );
              })}
            </div>

            {!isSadeceBozum && (
              <div className="grid grid-cols-2 gap-3 pt-1">
                <div>
                  <label className="block text-[11px] font-bold text-[#494D5F] mb-1">
                    POS Banka Komisyonu (%)
                  </label>
                  <input
                    type="number"
                    step="0.1"
                    min="0"
                    max="20"
                    disabled={
                      !paymentMethod.startsWith('KART') ||
                      calc.netPayableToCustomerTl > 0
                    }
                    value={posCommissionPercent}
                    onChange={(e) => setPosCommissionPercent(e.target.value)}
                    className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-bold text-[#010109] tabular-nums disabled:opacity-50 focus:outline-none focus:bg-white focus:border-[#023E8A]"
                  />
                </div>

                <div>
                  <label className="block text-[11px] font-bold text-[#494D5F] mb-1">
                    Minimum Kâr Marjı Eşiği (%)
                  </label>
                  <input
                    type="text"
                    inputMode="decimal"
                    value={minMarginPercent}
                    onChange={(e) => {
                      const v = e.target.value;
                      if (/^\d*([.,]\d*)?$/.test(v)) {
                        setMinMarginPercent(v);
                      }
                    }}
                    placeholder="0 veya 0,1"
                    className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-bold text-[#010109] tabular-nums focus:outline-none focus:bg-white focus:border-[#023E8A]"
                  />
                </div>
              </div>
            )}
          </section>

          {/* 4. Özet, Koyu Mavi Gradient Toplam Kartı, Zararına Satış Engeli ve Bilsoft Onay Kartı */}
          <section
            className={`bs-card overflow-hidden ${
              isSadeceBozum ? '!border-[#F48220]/50' : ''
            }`}
          >
            {/* Koyu Mavi Gradient Öne Çıkan Toplam Şeridi */}
            <div className="bg-bilsoft-gradient px-5 py-4 text-white">
              <div className="flex items-center justify-between gap-2 mb-2">
                <span className="text-[11px] font-bold uppercase tracking-wider text-[#E5F0FF]">
                  {isSadeceBozum
                    ? 'Müşteriye Ödenecek Net Tutar'
                    : calc.netPayableToCustomerTl > 0
                    ? 'Müşteriye Ödenecek Takas Farkı'
                    : 'Müşteriden Net Tahsilat'}
                </span>
                <span className="text-[10px] font-extrabold px-2.5 py-0.5 rounded-full bg-white/15 border border-white/25 text-[#FFD583] shrink-0">
                  {isSadeceBozum
                    ? 'Bozum • ALIŞ (BZM-)'
                    : isTakas
                    ? 'Takas • SATIŞ + BOZUM'
                    : saleMode === 'SARRAFIYE'
                    ? 'Mod A • Hazır Kur'
                    : 'Mod B • Terazi'}
                </span>
              </div>

              <div className="flex items-baseline justify-between gap-3 tabular-nums">
                <span className="text-3xl font-black tracking-tight text-white">
                  {formatPrice(
                    isSadeceBozum || calc.netPayableToCustomerTl > 0
                      ? calc.netPayableToCustomerTl
                      : calc.netCollectibleTl,
                    2
                  )}{' '}
                  <span className="text-lg font-bold text-[#FFD583]">₺</span>
                </span>
                <span className="text-xs font-bold text-[#E5F0FF] text-right">
                  {isSadeceBozum
                    ? `+${formatPrice(calc.scrapPureHasGrams, 3)} gr Has Giriş`
                    : `Net Kâr: ${calc.netProfitTl >= 0 ? '+' : ''}${formatPrice(calc.netProfitHasGrams, 3)} gr Has`}
                </span>
              </div>
            </div>

            <div className="p-5 space-y-4">
              {isSadeceBozum ? (
                /* SADECE BOZUM ÖZETİ */
                <div className="space-y-2.5 text-sm tabular-nums">
                  <div className="flex justify-between text-[#616371]">
                    <span>Bozum Kalemi Sayısı</span>
                    <span className="font-bold text-[#010109]">
                      {calc.validScrapCount} kalem
                    </span>
                  </div>

                  <div className="flex justify-between text-[#616371]">
                    <span>
                      {isLockActive ? 'Kilitli Has Alış Kuru' : 'Canlı Has Alış Kuru'}
                    </span>
                    <span className="font-bold text-[#010109]">
                      {formatPrice(activeHasBuy, 2)} ₺/gr
                    </span>
                  </div>

                  <div className="flex justify-between items-center bg-[#FFF4D8] px-3.5 py-2.5 rounded-xl border border-[#FFD583] text-xs">
                    <span className="font-bold text-[#A95308]">
                      Kasaya Giren Toplam Saf Has Altın
                    </span>
                    <span className="font-black text-[#E16F0B] text-sm">
                      +{formatPrice(calc.scrapPureHasGrams, 3)} gr Has
                    </span>
                  </div>

                  <div className="text-[11px] text-[#616371] bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl px-3 py-2">
                    Onaylandığında satış tutarı <strong>0 ₺</strong> bırakılır ve Bilsoft&apos;a yalnızca{' '}
                    <strong className="text-[#E16F0B]">ALIŞ / BOZUM (BZM-)</strong> faturası işlenir.
                  </div>
                </div>
              ) : (
                /* SATIŞ VE TAKAS ÖZETİ */
                <div className="space-y-2.5 text-sm tabular-nums">
                  <div className="flex justify-between text-[#616371]">
                    <span>Saf Altın Maliyeti ({formatPrice(calc.pureGoldSold, 3)} gr Has)</span>
                    <span className="font-bold text-[#010109]">
                      {formatPrice(calc.productGoldCostTl, 2)} ₺
                    </span>
                  </div>

                  <div className="flex justify-between text-[#616371]">
                    <span>
                      {saleMode === 'SARRAFIYE'
                        ? `Vitrin Satış (${quantity || 0} Adet × ${formatPrice(calc.unitSalePriceTl, activeSarrafiyeRate.decimalPlaces)} ₺ − İskonto)`
                        : 'Ürün Brüt Satış Fiyatı (İşçilik − İskonto)'}
                    </span>
                    <span className="font-bold text-[#010109]">
                      {formatPrice(calc.grossSalePriceTl, 2)} ₺
                    </span>
                  </div>

                  {isTakas && calc.scrapDeductionTl > 0 && (
                    <div className="flex justify-between text-[#E16F0B]">
                      <span>
                        Takas / Bozum Alışı ({formatPrice(calc.scrapPureHasGrams, 3)} gr Has)
                      </span>
                      <span className="font-bold">
                        -{formatPrice(calc.scrapDeductionTl, 2)} ₺
                      </span>
                    </div>
                  )}

                  {calc.posCommissionTl > 0 && (
                    <div className="flex justify-between text-[#B91228]">
                      <span>POS Banka Komisyon Kesintisi (%{calc.commPct})</span>
                      <span className="font-bold">
                        -{formatPrice(calc.posCommissionTl, 2)} ₺
                      </span>
                    </div>
                  )}

                  <div className="flex justify-between pt-2.5 border-t border-[#E4E4E7] text-xs text-[#616371]">
                    <span>Minimum Güvenli Satış Tabanı (%{calc.minMargin} marj)</span>
                    <span className="font-bold text-[#010109]">
                      {formatPrice(calc.minimumAllowedSaleTl, 2)} ₺
                    </span>
                  </div>

                  <div className="flex justify-between items-center bg-[#F3F3F4] px-3.5 py-2.5 rounded-xl border border-[#E4E4E7] text-xs">
                    <span className="font-bold text-[#494D5F]">Tahmini Net İşlem Kârı</span>
                    <span
                      className={`font-extrabold ${
                        calc.netProfitTl >= 0 ? 'text-[#178541]' : 'text-[#B91228]'
                      }`}
                    >
                      {calc.netProfitTl >= 0 ? '+' : ''}
                      {formatPrice(calc.netProfitTl, 2)} ₺ (
                      {calc.netProfitHasGrams >= 0 ? '+' : ''}
                      {formatPrice(calc.netProfitHasGrams, 3)} gr Has)
                    </span>
                  </div>

                  {calc.isZeroLaborZeroProfit && (
                    <div className="text-[11px] font-semibold text-[#007D8C] bg-[#CBF1F3]/50 border border-[#007D8C]/25 rounded-xl px-3 py-2">
                      İşçilik 0 ₺ olduğu için kâr marjı %0&apos;dır (yalnızca Has satış kuru).
                    </div>
                  )}
                </div>
              )}

              {/* TAKAS BOZUM EKSİK UYARISI */}
              {isTakas && !calc.hasValidScrap && (
                <div className="bg-[#FFEFC7] border border-[#FFA41B]/50 rounded-xl p-3 text-xs font-semibold text-[#A95308]">
                  Takas modunda en az 1 hurda veya sarrafiye bozum kalemi eklemelisiniz (bozum yoksa üstten{' '}
                  <button
                    type="button"
                    onClick={() => handleTransactionTypeChange('Satis')}
                    className="underline font-extrabold text-[#023E8A]"
                  >
                    Satış
                  </button>{' '}
                  moduna geçin).
                </div>
              )}

              {/* ZARARINA SATIŞ ENGELİ UYARISI & ESNEK ONAY KUTUSU */}
              {!isSadeceBozum && calc.isBelowMinMargin && (
                <div className="bg-[#F8D9DF] border-2 border-[#E73A41] rounded-xl p-4 space-y-2.5">
                  <div className="flex items-center gap-2 text-[#B91228] font-extrabold text-sm">
                    <ShieldAlert className="w-5 h-5 shrink-0" />
                    <span>ZARARINA SATIŞ ENGELİ DEVREDE!</span>
                  </div>
                  <p className="text-xs text-[#8D1932] leading-relaxed">
                    POS komisyonu düşüldükten sonraki net satış tutarı (
                    <strong className="tabular-nums">
                      {formatPrice(calc.effectiveNetRevenueTl, 2)} ₺
                    </strong>
                    ), belirlenen minimum %{calc.minMargin} marjlı taban fiyatın (
                    <strong className="tabular-nums">
                      {formatPrice(calc.minimumAllowedSaleTl, 2)} ₺
                    </strong>
                    ){' '}
                    <strong className="tabular-nums">
                      {formatPrice(calc.shortageTl, 2)} ₺
                    </strong>{' '}
                    altında! Satışı onaylamak için iskontoyu azaltın
                    {saleMode === 'GRAM' ? ', işçiliği artırın' : ''} veya aşağıdan eşik altı satışı onaylayın.
                  </p>
                  <label className="flex items-center gap-2.5 pt-2 border-t border-[#E73A41]/25 cursor-pointer select-none">
                    <input
                      type="checkbox"
                      checked={allowBelowMargin}
                      onChange={(e) => setAllowBelowMargin(e.target.checked)}
                      className="w-4 h-4 rounded border-[#B91228] accent-[#B91228]"
                    />
                    <span className="text-xs font-extrabold text-[#8D1932]">
                      Eşik altı / zararına satışı yine de onayla
                    </span>
                  </label>
                </div>
              )}

              {errorMsg && (
                <div className="bg-[#F8D9DF] border border-[#E73A41]/40 rounded-xl p-3 text-xs font-semibold text-[#B91228]">
                  {errorMsg}
                </div>
              )}

              {/* ONAY VE BİLSOFT'A İŞLE CTA BUTONU (Turmeric #F48220) */}
              <button
                type="button"
                disabled={submitting || !calc.canSubmit}
                onClick={handleCheckout}
                className={`w-full py-3.5 px-4 rounded-xl text-sm font-extrabold flex items-center justify-center gap-2 shadow-[0_6px_18px_rgba(244,130,32,0.28)] transition ${
                  !isSadeceBozum && calc.blockedByGuard
                    ? 'bg-[#F8D9DF] text-[#B91228]/60 border border-[#E73A41]/30 shadow-none cursor-not-allowed'
                    : 'bg-[#F48220] hover:bg-[#E16F0B] text-white disabled:opacity-50'
                }`}
              >
                <Send className="w-4 h-4" />
                <span>
                  {submitting
                    ? 'Bilsoft Kaydı Oluşturuluyor...'
                    : isSadeceBozum
                    ? "Bozumu Onayla ve Bilsoft'a Alış İşle"
                    : calc.blockedByGuard
                    ? 'Satış Engellendi (Minimum Marj Altı)'
                    : isTakas
                    ? "Takası Onayla (Satış + Bozum Faturası İşle)"
                    : allowBelowMargin && calc.isBelowMinMargin
                    ? "Eşik Altı Satışı Onayla ve Bilsoft'a İşle"
                    : "Satışı Onayla ve Bilsoft'a İşle"}
                </span>
              </button>

              {/* Başarılı Fatura Fişi */}
              {checkoutResult?.success && (
                <div
                  className={`rounded-xl p-4 space-y-2 border ${
                    checkoutResult.transactionType === 'SadeceBozum'
                      ? 'bg-[#FFF4D8] border-[#FFD583]'
                      : 'bg-[#ECFCF2] border-[#1EA853]/30'
                  }`}
                >
                  <div
                    className={`flex flex-wrap items-center gap-2 font-extrabold text-sm ${
                      checkoutResult.transactionType === 'SadeceBozum'
                        ? 'text-[#E16F0B]'
                        : 'text-[#116130]'
                    }`}
                  >
                    <CheckCircle2 className="w-5 h-5" />
                    {checkoutResult.transactionType === 'SadeceBozum' ? (
                      <span>Bozum Alış İşlendi: {checkoutResult.evrakNo}</span>
                    ) : checkoutResult.bozumEvrakNo ? (
                      <span>
                        Satış: {checkoutResult.evrakNo} • Bozum: {checkoutResult.bozumEvrakNo}
                      </span>
                    ) : (
                      <span>Fatura İşlendi: {checkoutResult.evrakNo}</span>
                    )}
                  </div>
                  <p className="text-xs text-[#010109]">{checkoutResult.message}</p>
                  <div
                    className={`flex items-center justify-between pt-2 border-t text-xs ${
                      checkoutResult.transactionType === 'SadeceBozum'
                        ? 'border-[#FFD583]'
                        : 'border-[#1EA853]/25'
                    }`}
                  >
                    <span className="font-semibold text-[#494D5F] tabular-nums">
                      {checkoutResult.transactionType === 'SadeceBozum'
                        ? `Kasaya Giren: +${formatPrice(checkoutResult.scrapTotalPureHasGrams, 3)} gr Has (${formatPrice(checkoutResult.netPayableToCustomerTl, 2)} ₺)`
                        : `Net Kâr: ${checkoutResult.netProfitHasGrams >= 0 ? '+' : ''}${formatPrice(checkoutResult.netProfitHasGrams, 3)} gr Has`}
                    </span>
                    <button
                      type="button"
                      onClick={onNavigateToAnalysis}
                      className={`inline-flex items-center gap-1 font-bold hover:underline ${
                        checkoutResult.transactionType === 'SadeceBozum'
                          ? 'text-[#A95308]'
                          : 'text-[#023E8A]'
                      }`}
                    >
                      <Scale className="w-3.5 h-3.5" />
                      <span>Has Kâr/Zarar Ekranında Gör</span>
                      <ArrowRight className="w-3.5 h-3.5" />
                    </button>
                  </div>
                </div>
              )}
            </div>
          </section>
        </div>
      </div>
    </div>
  );
}
