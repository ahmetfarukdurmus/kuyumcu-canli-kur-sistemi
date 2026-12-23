import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  Layers,
  LogIn,
  LogOut,
  RefreshCw,
  CheckCircle2,
  AlertTriangle,
  Plus,
  Trash2,
  Edit3,
  Wifi,
  Package,
  Barcode,
  ShoppingCart,
  Users,
  Building2,
  Landmark,
  FileSpreadsheet,
  Printer,
  Download,
  Search,
  Send,
  Globe,
  KeyRound,
  ShieldCheck,
} from 'lucide-react';
import { api } from '../services/api';
import { formatPrice } from '../utils/formatters';

const SUB_TABS = [
  { id: 'auth-pos', label: 'Giriş & POS/Banka Ayarı', icon: KeyRound },
  { id: 'inventory', label: 'Envanter & Stok Ekle', icon: Package },
  { id: 'sales', label: 'Cari & Barkod Satış', icon: ShoppingCart },
  { id: 'reports-tcmb', label: 'Rapor, Kasa/Banka & TCMB', icon: FileSpreadsheet },
];

const PROVIDER_TYPES = ['FizikiPOS', 'SanalPOS', 'BankaAPI'];

function extractList(res) {
  if (!res) return [];
  if (Array.isArray(res)) return res;
  const data = res.data ?? res;
  if (Array.isArray(data)) return data;
  if (data && typeof data === 'object') {
    for (const key of ['items', 'list', 'data', 'records', 'results', 'rows']) {
      if (Array.isArray(data[key])) return data[key];
    }
  }
  return [];
}

function pick(obj, keys, fallback = '') {
  if (!obj || typeof obj !== 'object') return fallback;
  const lowerMap = {};
  for (const existingKey of Object.keys(obj)) {
    lowerMap[existingKey.toLowerCase()] = existingKey;
  }
  for (const k of keys) {
    const actualKey = obj[k] !== undefined ? k : lowerMap[k.toLowerCase()];
    if (actualKey !== undefined) {
      const val = obj[actualKey];
      if (val !== undefined && val !== null && val !== '') {
        return val;
      }
    }
  }
  return fallback;
}

function firstMeaningfulString(obj, excludeKeys = []) {
  if (!obj || typeof obj !== 'object') return '';
  const excluded = new Set(excludeKeys.map((k) => k.toLowerCase()));
  for (const [k, v] of Object.entries(obj)) {
    if (excluded.has(k.toLowerCase())) continue;
    if (typeof v === 'string' && v.trim().length > 0 && !/^\d+$/.test(v.trim())) {
      return v.trim();
    }
  }
  return '';
}

function formatLookupLabel(item, extraKeys, fallbackPrefix, id) {
  const label = pick(
    item,
    [...extraKeys, 'name', 'title', 'ad', 'text', 'description', 'shortName', 'code'],
    ''
  );
  if (label) return String(label);
  const guessed = firstMeaningfulString(item, ['id', 'createdAt', 'updatedAt']);
  return guessed || `${fallbackPrefix} #${id}`;
}

function formatCurrencyLabel(cur, id) {
  const code = String(
    pick(cur, ['currencyCode', 'code', 'kod', 'isoCode', 'ublCode', 'shortName'], '')
  ).trim();
  const name = String(
    pick(cur, ['currencyName', 'name', 'ad', 'title', 'dovizAdi', 'description', 'aciklama'], '')
  ).trim();
  const symbol = String(pick(cur, ['symbol', 'sembol', 'sign'], '')).trim();

  if (code && name && code.toLowerCase() !== name.toLowerCase()) {
    return `${code} — ${name}${symbol ? ` (${symbol})` : ''}`;
  }
  if (code) return `${code}${symbol ? ` (${symbol})` : ''}`;
  if (name) return `${name}${symbol ? ` (${symbol})` : ''}`;

  const guessed = firstMeaningfulString(cur, ['id', 'currencyId']);
  return guessed || `Döviz #${id}`;
}

function extractTaxRate(tx) {
  const raw = pick(
    tx,
    ['rate', 'taxPercent', 'percent', 'oran', 'vergiOran', 'kdvOran', 'defaultRate', 'taxRate', 'ratio'],
    null
  );
  if (raw === null || raw === '') return null;
  const num = Number(raw);
  return Number.isFinite(num) ? num : null;
}

function formatTaxLabel(tx, id) {
  const name = String(
    pick(
      tx,
      ['taxName', 'name', 'ad', 'title', 'vergiAdi', 'taxTypeName', 'shortName', 'description', 'taxCode', 'code'],
      ''
    )
  ).trim();
  const rate = extractTaxRate(tx);

  if (name && rate !== null) {
    return name.includes('%') || name.includes(String(rate))
      ? name
      : `${name} %${rate}`;
  }
  if (name) return name;
  if (rate !== null) return `KDV %${rate}`;

  const guessed = firstMeaningfulString(tx, ['id', 'taxId']);
  return guessed || `Vergi #${id}`;
}

function extractNumericOrNull(obj, keys) {
  const raw = pick(obj, keys, null);
  if (raw === null || raw === '') return null;
  const num = Number(raw);
  return Number.isFinite(num) ? num : null;
}

function extractStockBarcode(obj) {
  if (!obj || typeof obj !== 'object') return '';
  const direct = pick(obj, ['barcode', 'barcodeNo', 'barkod', 'firstBarcode', 'defaultBarcode'], '');
  if (direct) return String(direct).trim();

  const barcodeArrays = [
    obj.barcodes,
    obj.subUnits?.[0]?.barcodes,
    obj.variants?.[0]?.barcodes,
    obj.variants?.[0]?.subUnits?.[0]?.barcodes,
  ];
  for (const arr of barcodeArrays) {
    if (Array.isArray(arr) && arr.length > 0) {
      const first = arr[0];
      if (typeof first === 'string' && first.trim()) return first.trim();
      const val = pick(first, ['barcode', 'barcodeNo', 'value', 'code'], '');
      if (val) return String(val).trim();
    }
  }
  return '';
}

function extractPriceFromArray(prices, isPurchase = false) {
  if (!Array.isArray(prices) || prices.length === 0) return null;
  const matched = prices.find((p) => p?.isPurchase === isPurchase);
  const candidate = matched || (!isPurchase ? prices.find((p) => p?.isPurchase !== true) : null);
  if (!candidate) return null;
  return extractNumericOrNull(candidate, ['price', 'unitPrice', 'amount', 'value', 'fiyat', 'priceWithTax']);
}

function extractStockSellPrice(obj) {
  if (!obj || typeof obj !== 'object') return null;
  const direct = extractNumericOrNull(obj, [
    'sellPrice',
    'sellingPrice',
    'salePrice',
    'salesPrice',
    'saleUnitPrice',
    'firstSalePrice',
    'defaultSalePrice',
    'satisFiyat',
    'satisFiyati',
    'sFiyat',
    'unitPrice',
    'price',
  ]);
  if (direct !== null && direct > 0) return direct;

  const nested =
    extractPriceFromArray(obj.prices, false) ??
    extractPriceFromArray(obj.stockPrices, false) ??
    extractPriceFromArray(obj.variantPrices, false) ??
    extractPriceFromArray(obj.subUnitPrices, false) ??
    extractPriceFromArray(obj.subUnits?.[0]?.prices, false) ??
    extractPriceFromArray(obj.variants?.[0]?.prices, false) ??
    extractPriceFromArray(obj.variants?.[0]?.subUnits?.[0]?.prices, false);

  return nested !== null ? nested : direct;
}

function extractStockBalance(obj) {
  if (!obj || typeof obj !== 'object') return null;
  return extractNumericOrNull(obj, [
    'balance',
    'stockBalance',
    'availableBalance',
    'totalBalance',
    'currentBalance',
    'remainingQuantity',
    'onHandQuantity',
    'quantity',
    'miktar',
    'kalanMiktar',
    'bakiye',
    'netBalance',
  ]);
}

function extractStockCategory(obj, categoryNameById) {
  if (!obj || typeof obj !== 'object') return '';
  const direct = pick(obj, ['categoryName', 'stockCategoryName', 'kategoriAdi', 'groupName'], '');
  if (direct) return String(direct).trim();

  if (Array.isArray(obj.categories) && obj.categories.length > 0) {
    const first = obj.categories[0];
    const catName = pick(first, ['name', 'categoryName', 'stockCategoryName', 'title'], '');
    if (catName) return String(catName).trim();
    const catId = pick(first, ['stockCategoryId', 'categoryId', 'id'], '');
    if (catId !== '' && categoryNameById[String(catId)]) {
      return categoryNameById[String(catId)];
    }
  }

  const cid = pick(obj, ['categoryId', 'stockCategoryId'], '');
  if (cid !== '' && categoryNameById[String(cid)]) {
    return categoryNameById[String(cid)];
  }
  return '';
}

function extractStockCode(obj) {
  if (!obj || typeof obj !== 'object') return '';
  const direct = pick(obj, ['stockCode', 'code', 'kod', 'customCode', 'sellerItemIdentification'], '');
  if (direct) return String(direct).trim();
  const customCodes = obj.customCodes || obj.variants?.[0]?.customCodes;
  if (Array.isArray(customCodes) && customCodes.length > 0) {
    const val = pick(customCodes[0], ['value', 'code'], '');
    if (val) return String(val).trim();
  }
  return '';
}

function toIsoLocalDateTime(date = new Date()) {
  const pad = (n) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}:${pad(date.getSeconds())}`;
}

function toYmd(date = new Date()) {
  const pad = (n) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

function extractBarcodeValue(res) {
  const d = res?.data ?? res;
  if (typeof d === 'string') return d.trim();
  if (typeof d === 'number') return String(d);
  if (d && typeof d === 'object') {
    return String(pick(d, ['barcode', 'barcodeNo', 'value', 'code'], '')).trim();
  }
  return '';
}

function extractDocumentNo(res) {
  const d = res?.data ?? res;
  if (typeof d === 'string') return d.trim();
  if (d && typeof d === 'object') {
    return String(pick(d, ['documentNo', 'evrakNo', 'number', 'value', 'code'], '')).trim();
  }
  return '';
}

function csvEscape(value) {
  const str = String(value ?? '');
  if (str.includes(',') || str.includes('"') || str.includes('\n')) {
    return `"${str.replace(/"/g, '""')}"`;
  }
  return str;
}

function downloadCsv(filename, headers, rows) {
  const lines = [
    headers.map(csvEscape).join(';'),
    ...rows.map((r) => r.map(csvEscape).join(';')),
  ];
  const blob = new Blob([`\uFEFF${lines.join('\r\n')}`], {
    type: 'text/csv;charset=utf-8;',
  });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.setAttribute('download', filename);
  document.body.appendChild(link);
  link.click();
  document.body.removeChild(link);
  URL.revokeObjectURL(url);
}

const EMPTY_POS_FORM = {
  id: null,
  name: '',
  providerType: 'FizikiPOS',
  bankName: '',
  host: '',
  port: '',
  username: '',
  password: '',
  secretKey: '',
  bilsoftBankAccountId: '',
  invoicePrefix: 'SAT-',
  isActive: true,
  isDefault: false,
  hasPassword: false,
  hasSecretKey: false,
};

export default function BilsoftV5HubPage({
  initialAuthState = null,
  onAuthStateChange = null,
  onLogout = null,
}) {
  const [subTab, setSubTab] = useState('auth-pos');
  const [toast, setToast] = useState(null);

  const showToast = useCallback((type, message) => {
    setToast({ type, message });
    setTimeout(() => {
      setToast((prev) => (prev?.message === message ? null : prev));
    }, 5000);
  }, []);

  // ==================== 1. AUTH & POS/BANKA AYARLARI ====================
  const [authState, setAuthState] = useState(initialAuthState);
  const [authLoading, setAuthLoading] = useState(false);

  useEffect(() => {
    if (initialAuthState) {
      setAuthState(initialAuthState);
    }
  }, [initialAuthState]);

  const isV5Connected = Boolean(authState?.connected ?? authState?.isAuthenticated);
  const [loginForm, setLoginForm] = useState({
    taxNo: '',
    username: '',
    password: '',
    branchId: '',
  });

  const [posProfiles, setPosProfiles] = useState([]);
  const [posForm, setPosForm] = useState(EMPTY_POS_FORM);
  const [posSaving, setPosSaving] = useState(false);
  const [posTestResult, setPosTestResult] = useState(null);
  const [bankAccounts, setBankAccounts] = useState([]);

  // ==================== 2. ENVANTER & STOK EKLE ====================
  const [stocks, setStocks] = useState([]);
  const [variantsWithBalance, setVariantsWithBalance] = useState([]);
  const [inventoryView, setInventoryView] = useState('stocks'); // 'stocks' | 'variants'
  const [inventorySearch, setInventorySearch] = useState('');
  const [inventoryLoading, setInventoryLoading] = useState(false);

  const [categories, setCategories] = useState([]);
  const [brands, setBrands] = useState([]);
  const [stockTypes, setStockTypes] = useState([]);
  const [units, setUnits] = useState([]);
  const [currencies, setCurrencies] = useState([]);
  const [taxes, setTaxes] = useState([]);
  const [lookupsLoading, setLookupsLoading] = useState(false);

  const [stockForm, setStockForm] = useState({
    name: '',
    customCode: '',
    categoryId: '',
    stockBrandId: '',
    stockTypeId: '',
    stockUnitId: '',
    currencyId: '',
    taxId: '',
    taxRate: '0',
    purchasePrice: '0',
    sellPrice: '0',
    barcode: '',
    autoBarcode: true,
    barcodeType: '',
  });
  const [generatingBarcode, setGeneratingBarcode] = useState(false);
  const [creatingStock, setCreatingStock] = useState(false);
  const [createdStockInfo, setCreatedStockInfo] = useState(null);

  // ==================== 3. CARİ & BARKOD SATIŞ ====================
  const [currents, setCurrents] = useState([]);
  const [selectedCurrentId, setSelectedCurrentId] = useState('');
  const [showNewCurrentForm, setShowNewCurrentForm] = useState(false);
  const [newCurrentForm, setNewCurrentForm] = useState({
    title: '',
    currentGroupId: '',
    currentGroupName: '',
    taxNo: '',
    taxOffice: '',
    phone: '',
    mail: '',
  });
  const [creatingCurrent, setCreatingCurrent] = useState(false);

  const [safes, setSafes] = useState([]);
  const [selectedSafeId, setSelectedSafeId] = useState('');
  const [invoiceMode, setInvoiceMode] = useState('SALE'); // 'SALE' (1/1) | 'PURCHASE' (2/2)
  const [documentNo, setDocumentNo] = useState('');
  const [invoiceDescription, setInvoiceDescription] = useState('');
  const [barcodeInput, setBarcodeInput] = useState('');
  const [barcodeLookingUp, setBarcodeLookingUp] = useState(false);
  const [selectableVariants, setSelectableVariants] = useState([]);
  const [cart, setCart] = useState([]);
  const [submittingInvoice, setSubmittingInvoice] = useState(false);
  const [createdInvoiceInfo, setCreatedInvoiceInfo] = useState(null);
  const barcodeInputRef = useRef(null);

  // ==================== 4. RAPOR, KASA/BANKA & TCMB ====================
  const [reportStartDate, setReportStartDate] = useState(toYmd());
  const [reportEndDate, setReportEndDate] = useState(toYmd());
  const [endOfDayReport, setEndOfDayReport] = useState(null);
  const [reportLoading, setReportLoading] = useState(false);
  const [currentsWithBalance, setCurrentsWithBalance] = useState([]);
  const [balancesLoading, setBalancesLoading] = useState(false);

  const [tcmbData, setTcmbData] = useState(null);
  const [tcmbLoading, setTcmbLoading] = useState(false);
  const [tcmbSearch, setTcmbSearch] = useState('');

  // Varsayılan POS profilinden fatura prefix'ini çöz
  const activeInvoicePrefix = useMemo(() => {
    const def = posProfiles.find((p) => p.isDefault && p.isActive) || posProfiles.find((p) => p.isActive);
    return def?.invoicePrefix || 'SAT-';
  }, [posProfiles]);

  // İlk yükleme: V5 durum + POS profilleri + TCMB
  const refreshAuthAndPos = useCallback(async () => {
    try {
      const [statusRes, profilesRes] = await Promise.all([
        api.bilsoftV5Status(),
        api.posSettingsList(),
      ]);
      setAuthState(statusRes);
      onAuthStateChange?.(statusRes);
      setPosProfiles(Array.isArray(profilesRes) ? profilesRes : []);
    } catch (err) {
      showToast('error', err.message || 'Başlangıç bilgileri alınamadı.');
    }
  }, [showToast, onAuthStateChange]);

  const loadBankAccounts = useCallback(async () => {
    try {
      const res = await api.bilsoftV5GetBankAccountsWithBalance({});
      setBankAccounts(extractList(res));
    } catch {
      // V5 oturumu kapalıysa sessizce boş bırak
    }
  }, []);

  const loadTcmbRates = useCallback(
    async (forceRefresh = false) => {
      setTcmbLoading(true);
      try {
        const res = await api.tcmbGetRates(forceRefresh);
        setTcmbData(res);
      } catch (err) {
        showToast('error', err.message || 'TCMB kurları alınamadı.');
      } finally {
        setTcmbLoading(false);
      }
    },
    [showToast]
  );

  useEffect(() => {
    refreshAuthAndPos();
    loadTcmbRates(false);
  }, [refreshAuthAndPos, loadTcmbRates]);

  useEffect(() => {
    if (isV5Connected) {
      loadBankAccounts();
    }
  }, [isV5Connected, loadBankAccounts]);

  // ==================== TAB 1 HANDLERS ====================
  const handleV5Login = async (e, useConfiguredOnly = false) => {
    if (e) e.preventDefault();
    setAuthLoading(true);
    try {
      const payload = useConfiguredOnly
        ? {}
        : {
            taxNo: loginForm.taxNo.trim() || null,
            username: loginForm.username.trim() || null,
            password: loginForm.password || null,
            branchId: loginForm.branchId.trim() || null,
          };
      const res = await api.bilsoftV5Login(payload);
      setLoginForm((prev) => ({ ...prev, password: '' }));
      const nextState = {
        ...(authState || {}),
        connected: Boolean(res.connected),
        isAuthenticated: Boolean(res.connected),
        expiresAt: res.expiresAt || null,
        tokenExpiresAtUtc: res.expiresAt || null,
        selectedBranchId: res.selectedBranchId || null,
        selectedBranchName: res.selectedBranchName || null,
        statusMessage: res.message || 'Bilsoft V5 oturumu açıldı.',
      };
      setAuthState(nextState);
      onAuthStateChange?.(nextState);
      showToast('success', res.message || 'Bilsoft V5 oturumu açıldı.');
      await refreshAuthAndPos();
      await loadBankAccounts();
    } catch (err) {
      showToast('error', err.message || 'Bilsoft V5 giriş başarısız.');
    } finally {
      setAuthLoading(false);
    }
  };

  const handleV5Logout = async () => {
    setAuthLoading(true);
    try {
      if (onLogout) {
        await onLogout();
        return;
      }
      const res = await api.bilsoftV5Logout();
      showToast('success', res.message || 'Bilsoft V5 oturumu kapatıldı.');
      setBankAccounts([]);
      await refreshAuthAndPos();
    } catch (err) {
      showToast('error', err.message || 'Oturum kapatılamadı.');
    } finally {
      setAuthLoading(false);
    }
  };

  const handleV5QuickTest = async () => {
    setAuthLoading(true);
    try {
      const res = await api.bilsoftV5Test();
      showToast(res.success ? 'success' : 'error', res.message || 'V5 bağlantı testi tamamlandı.');
      await refreshAuthAndPos();
      if (res.success) await loadBankAccounts();
    } catch (err) {
      showToast('error', err.message || 'V5 bağlantı testi başarısız.');
    } finally {
      setAuthLoading(false);
    }
  };

  const handleSavePosProfile = async (e) => {
    e.preventDefault();
    if (!posForm.name.trim()) {
      showToast('error', 'Profil adı zorunludur.');
      return;
    }

    setPosSaving(true);
    try {
      const payload = {
        name: posForm.name.trim(),
        providerType: posForm.providerType,
        bankName: posForm.bankName.trim(),
        host: posForm.host.trim(),
        port: posForm.port !== '' ? Number(posForm.port) : null,
        username: posForm.username.trim(),
        password: posForm.password || null,
        secretKey: posForm.secretKey || null,
        bilsoftBankAccountId:
          posForm.bilsoftBankAccountId !== '' ? Number(posForm.bilsoftBankAccountId) : null,
        invoicePrefix: posForm.invoicePrefix.trim() || 'SAT-',
        isActive: Boolean(posForm.isActive),
        isDefault: Boolean(posForm.isDefault),
      };

      if (posForm.id) {
        await api.posSettingsUpdate(posForm.id, payload);
        showToast('success', 'POS/Banka profili güncellendi.');
      } else {
        await api.posSettingsCreate(payload);
        showToast('success', 'Yeni POS/Banka profili kaydedildi.');
      }

      setPosForm(EMPTY_POS_FORM);
      await refreshAuthAndPos();
    } catch (err) {
      showToast('error', err.message || 'POS profili kaydedilemedi.');
    } finally {
      setPosSaving(false);
    }
  };

  const handleEditPosProfile = (profile) => {
    setPosForm({
      id: profile.id,
      name: profile.name || '',
      providerType: profile.providerType || 'FizikiPOS',
      bankName: profile.bankName || '',
      host: profile.host || '',
      port: profile.port != null ? String(profile.port) : '',
      username: profile.username || '',
      password: '',
      secretKey: '',
      bilsoftBankAccountId:
        profile.bilsoftBankAccountId != null ? String(profile.bilsoftBankAccountId) : '',
      invoicePrefix: profile.invoicePrefix || 'SAT-',
      isActive: Boolean(profile.isActive),
      isDefault: Boolean(profile.isDefault),
      hasPassword: Boolean(profile.hasPassword),
      hasSecretKey: Boolean(profile.hasSecretKey),
    });
  };

  const handleDeletePosProfile = async (id) => {
    try {
      await api.posSettingsDelete(id);
      showToast('success', 'Profil silindi.');
      if (posForm.id === id) setPosForm(EMPTY_POS_FORM);
      await refreshAuthAndPos();
    } catch (err) {
      showToast('error', err.message || 'Profil silinemedi.');
    }
  };

  const handleTestPosProfile = async (id) => {
    setPosTestResult(null);
    try {
      const res = await api.posSettingsTest(id);
      setPosTestResult(res);
      showToast(res.success ? 'success' : 'error', res.message);
    } catch (err) {
      showToast('error', err.message || 'Bağlantı testi başarısız.');
    }
  };

  // ==================== TAB 2 HANDLERS (ENVANTER & STOK EKLE) ====================
  const loadInventoryData = useCallback(async () => {
    setInventoryLoading(true);
    try {
      const [stockRes, variantRes] = await Promise.all([
        api.bilsoftV5GetStocks({}),
        api.bilsoftV5GetVariantsWithBalance({}),
      ]);
      setStocks(extractList(stockRes));
      setVariantsWithBalance(extractList(variantRes));
    } catch (err) {
      showToast('error', err.message || 'V5 stok/varyant listesi alınamadı.');
    } finally {
      setInventoryLoading(false);
    }
  }, [showToast]);

  const loadStockLookups = useCallback(async () => {
    setLookupsLoading(true);
    try {
      const [catRes, brandRes, typeRes, unitRes, curRes, taxRes] = await Promise.all([
        api.bilsoftV5GetStockCategories({}),
        api.bilsoftV5GetStockBrands({}),
        api.bilsoftV5GetStockTypes({}),
        api.bilsoftV5GetStockUnits({}),
        api.bilsoftV5GetCurrencies({}),
        api.bilsoftV5GetTaxes({}),
      ]);

      const catList = extractList(catRes);
      const brandList = extractList(brandRes);
      const typeList = extractList(typeRes);
      const unitList = extractList(unitRes);
      const curList = extractList(curRes);
      const taxList = extractList(taxRes);

      setCategories(catList);
      setBrands(brandList);
      setStockTypes(typeList);
      setUnits(unitList);
      setCurrencies(curList);
      setTaxes(taxList);

      // Seçili olmayan alanlara gelen ilk gerçek ID ve KDV oranını otomatik seç
      const firstTaxRate = extractTaxRate(taxList[0]);
      setStockForm((prev) => ({
        ...prev,
        categoryId: prev.categoryId || String(pick(catList[0], ['stockCategoryId', 'id', 'categoryId'], '')),
        stockBrandId: prev.stockBrandId || String(pick(brandList[0], ['stockBrandId', 'id', 'brandId'], '')),
        stockTypeId: prev.stockTypeId || String(pick(typeList[0], ['stockTypeId', 'id', 'typeId'], '')),
        stockUnitId: prev.stockUnitId || String(pick(unitList[0], ['stockUnitId', 'id', 'unitId'], '')),
        currencyId: prev.currencyId || String(pick(curList[0], ['currencyId', 'id', 'dovizId', 'dovizTurId'], '')),
        taxId: prev.taxId || String(pick(taxList[0], ['taxId', 'id', 'vergiId'], '')),
        taxRate: !prev.taxId && firstTaxRate !== null ? String(firstTaxRate) : prev.taxRate,
      }));
    } catch (err) {
      showToast('error', err.message || 'Stok seçim listeleri yüklenemedi (V5 girişini kontrol edin).');
    } finally {
      setLookupsLoading(false);
    }
  }, [showToast]);

  useEffect(() => {
    if (subTab === 'inventory') {
      loadInventoryData();
      if (categories.length === 0) {
        loadStockLookups();
      }
    }
  }, [subTab, loadInventoryData, loadStockLookups, categories.length]);

  const handleGenerateBarcode = async () => {
    setGeneratingBarcode(true);
    try {
      const res = await api.bilsoftV5GenerateBarcode(stockForm.barcodeType || null);
      const code = extractBarcodeValue(res);
      if (!code) {
        showToast('error', 'Barkod yanıtından değer okunamadı.');
      } else {
        setStockForm((prev) => ({ ...prev, barcode: code }));
        showToast('success', `Yeni barkod üretildi: ${code}`);
      }
    } catch (err) {
      showToast('error', err.message || 'Barkod üretilemedi.');
    } finally {
      setGeneratingBarcode(false);
    }
  };

  const handleCreateStock = async (e) => {
    e.preventDefault();
    if (!stockForm.name.trim()) {
      showToast('error', 'Stok adı zorunludur.');
      return;
    }

    const categoryId = Number(stockForm.categoryId);
    const stockBrandId = Number(stockForm.stockBrandId);
    const stockTypeId = Number(stockForm.stockTypeId);
    const stockUnitId = Number(stockForm.stockUnitId);
    const currencyId = Number(stockForm.currencyId);
    const taxId = Number(stockForm.taxId);

    if (!categoryId || !stockBrandId || !stockTypeId || !stockUnitId || !currencyId || !taxId) {
      showToast('error', 'Kategori, marka, tip, birim, para birimi ve KDV alanlarını seçmelisiniz.');
      return;
    }

    setCreatingStock(true);
    setCreatedStockInfo(null);
    try {
      const taxRate = Number(stockForm.taxRate) || 0;
      const taxEntry = {
        taxId,
        rate: taxRate,
        isIncluded: true,
        isRateChangeable: true,
        isActive: true,
      };

      const manualBarcode = stockForm.barcode.trim();
      const barcodes = manualBarcode
        ? [
            {
              barcode: manualBarcode,
              barcodeType: stockForm.barcodeType !== '' ? Number(stockForm.barcodeType) : null,
              isActive: true,
            },
          ]
        : [];

      const payload = {
        name: stockForm.name.trim(),
        stockBrandId,
        stockTypeId,
        categoryId,
        isActive: true,
        categories: [{ stockCategoryId: categoryId, isActive: true }],
        variants: [
          {
            name: stockForm.name.trim(),
            isActive: true,
            isQuickAdd: true,
            sellerItemIdentification: '',
            buyerItemIdentification: '',
            customCodes: stockForm.customCode.trim()
              ? [
                  {
                    stockVariantCustomCodeValueId: null,
                    stockVariantCustomCodeId: null,
                    code: 'Stock Code',
                    value: stockForm.customCode.trim(),
                  },
                ]
              : [],
            attributes: [],
            subUnits: [
              {
                stockUnitId,
                isActive: true,
                barcodes,
                prices: [
                  {
                    price: Number(stockForm.purchasePrice) || 0,
                    currencyId,
                    isPurchase: true,
                    order: 1,
                    description: '',
                    isActive: true,
                    taxes: [taxEntry],
                  },
                  {
                    price: Number(stockForm.sellPrice) || 0,
                    currencyId,
                    isPurchase: false,
                    order: 2,
                    description: '',
                    isActive: true,
                    taxes: [taxEntry],
                  },
                ],
              },
            ],
            openingBalance: null,
          },
        ],
      };

      const res = await api.bilsoftV5CreateStock(payload, {
        autoBarcode: stockForm.autoBarcode && barcodes.length === 0,
        barcodeType: stockForm.barcodeType !== '' ? Number(stockForm.barcodeType) : null,
      });

      setCreatedStockInfo(res);
      showToast(
        'success',
        `Stok oluşturuldu (ID: ${res?.data?.stockId ?? '-'}${res?.generatedBarcode ? ` • Barkod: ${res.generatedBarcode}` : ''}).`
      );
      setStockForm((prev) => ({ ...prev, name: '', customCode: '', barcode: '' }));
      await loadInventoryData();
    } catch (err) {
      showToast('error', err.message || 'Stok oluşturulamadı.');
    } finally {
      setCreatingStock(false);
    }
  };

  // ==================== TAB 3 HANDLERS (CARİ & BARKOD SATIŞ) ====================
  const loadSalesLookups = useCallback(async () => {
    try {
      const [curRes, safeRes, bankRes, varRes, currListRes, taxListRes] = await Promise.all([
        api.bilsoftV5GetCurrentSelectionList({}),
        api.bilsoftV5GetSafesWithBalance({}),
        api.bilsoftV5GetBankAccountsWithBalance({}),
        api.bilsoftV5GetVariantSelectionList({}),
        currencies.length === 0 ? api.bilsoftV5GetCurrencies({}) : Promise.resolve(null),
        taxes.length === 0 ? api.bilsoftV5GetTaxes({}) : Promise.resolve(null),
      ]);

      const curList = extractList(curRes);
      const safeList = extractList(safeRes);
      const bankList = extractList(bankRes);
      const varList = extractList(varRes);

      setCurrents(curList);
      setSafes(safeList);
      setBankAccounts(bankList);
      setSelectableVariants(varList);

      if (currListRes) setCurrencies(extractList(currListRes));
      if (taxListRes) setTaxes(extractList(taxListRes));

      if (!selectedCurrentId && curList.length > 0) {
        setSelectedCurrentId(String(pick(curList[0], ['currentId', 'id'], '')));
      }
      if (!selectedSafeId && safeList.length > 0) {
        setSelectedSafeId(String(pick(safeList[0], ['safeId', 'id'], '')));
      }
    } catch (err) {
      showToast('error', err.message || 'Satış ekranı verileri yüklenemedi (V5 girişini kontrol edin).');
    }
  }, [currencies.length, taxes.length, selectedCurrentId, selectedSafeId, showToast]);

  const currentTabPrefix = invoiceMode === 'PURCHASE' ? 'BZM-' : activeInvoicePrefix;

  const applyPrefixedDocumentNo = useCallback(
    (rawNo, overridePrefix = null) => {
      const prefix = overridePrefix || currentTabPrefix;
      const cleaned = (rawNo || '').trim();
      if (!cleaned) {
        const now = new Date();
        const pad = (n) => String(n).padStart(2, '0');
        const seq = `${now.getFullYear()}${pad(now.getMonth() + 1)}${pad(now.getDate())}${pad(now.getHours())}${pad(now.getMinutes())}${pad(now.getSeconds())}`;
        return `${prefix}${seq}`;
      }
      if (prefix && !cleaned.toUpperCase().startsWith(prefix.toUpperCase())) {
        return `${prefix}${cleaned}`;
      }
      return cleaned;
    },
    [currentTabPrefix]
  );

  const handleFetchDocumentNo = useCallback(async () => {
    const invType = invoiceMode === 'PURCHASE' ? 2 : 1;
    try {
      const res = await api.bilsoftV5GetInvoiceDocumentNo({ invoiceType: invType });
      const raw = extractDocumentNo(res);
      setDocumentNo(applyPrefixedDocumentNo(raw));
    } catch {
      setDocumentNo(applyPrefixedDocumentNo(''));
    }
  }, [invoiceMode, applyPrefixedDocumentNo]);

  useEffect(() => {
    if (subTab === 'sales') {
      loadSalesLookups();
      if (!documentNo) {
        setDocumentNo(applyPrefixedDocumentNo(''));
      }
    }
  }, [subTab, loadSalesLookups, documentNo, applyPrefixedDocumentNo]);

  const handleCreateCurrent = async (e) => {
    e.preventDefault();
    if (!newCurrentForm.title.trim()) {
      showToast('error', 'Cari ünvanı zorunludur.');
      return;
    }
    const groupId = Number(newCurrentForm.currentGroupId);
    if (!groupId || groupId <= 0) {
      showToast('error', 'Geçerli bir Cari Grup ID (currentGroupId) girmelisiniz.');
      return;
    }

    setCreatingCurrent(true);
    try {
      const payload = {
        title: newCurrentForm.title.trim(),
        currentGroupId: groupId,
        currentGroupName: newCurrentForm.currentGroupName.trim(),
        taxNo: newCurrentForm.taxNo.trim(),
        taxOffice: newCurrentForm.taxOffice.trim(),
        detail: {
          website: '',
          phone: newCurrentForm.phone.trim(),
          mobile: '',
          fax: '',
          mail: newCurrentForm.mail.trim(),
          description: '',
        },
        addresses: [],
        contacts: [],
        tagIds: [],
        tagLinks: [],
        identifications: [],
        customCodes: [],
        bankAccounts: [],
        salesTerms: null,
      };

      const res = await api.bilsoftV5CreateCurrent(payload);
      const newId = res?.data?.currentId;
      showToast('success', `Yeni cari oluşturuldu: ${res?.data?.title || newCurrentForm.title} (ID: ${newId ?? '-'})`);
      setNewCurrentForm({
        title: '',
        currentGroupId: '',
        currentGroupName: '',
        taxNo: '',
        taxOffice: '',
        phone: '',
        mail: '',
      });
      setShowNewCurrentForm(false);
      await loadSalesLookups();
      if (newId) setSelectedCurrentId(String(newId));
    } catch (err) {
      showToast('error', err.message || 'Cari oluşturulamadı.');
    } finally {
      setCreatingCurrent(false);
    }
  };

  const addVariantObjectToCart = useCallback(
    (rawVariant, fallbackBarcode = '') => {
      if (!rawVariant || typeof rawVariant !== 'object') return;

      const stockVariantId = Number(pick(rawVariant, ['stockVariantId', 'variantId', 'id'], 0));
      const subUnits = Array.isArray(rawVariant.subUnits) ? rawVariant.subUnits : [];
      const firstSub = subUnits[0] || {};
      const stockSubUnitId = Number(
        pick(rawVariant, ['stockSubUnitId', 'subUnitId'], pick(firstSub, ['stockSubUnitId', 'id'], 0))
      );
      const name = String(
        pick(rawVariant, ['stockVariantName', 'variantName', 'stockName', 'name', 'title'], 'V5 Ürün')
      );
      const barcode = String(
        pick(rawVariant, ['barcode', 'barcodeNo'], fallbackBarcode || '')
      );
      const unitName = String(
        pick(rawVariant, ['unitName', 'stockSubUnitName', 'unit'], pick(firstSub, ['unitName', 'name'], 'ADET'))
      );

      // Satış fiyatını bul
      let unitPrice = Number(pick(rawVariant, ['sellPrice', 'salePrice', 'unitPrice', 'price'], 0));
      if (!unitPrice && Array.isArray(rawVariant.prices)) {
        const salePriceObj = rawVariant.prices.find((p) => p.isPurchase === false) || rawVariant.prices[0];
        unitPrice = Number(salePriceObj?.price || 0);
      }
      if (!unitPrice && Array.isArray(firstSub.prices)) {
        const salePriceObj = firstSub.prices.find((p) => p.isPurchase === false) || firstSub.prices[0];
        unitPrice = Number(salePriceObj?.price || 0);
      }

      const defaultTaxId = Number(pick(taxes[0], ['taxId', 'id'], 0));
      const taxPercent = Number(pick(rawVariant, ['taxPercent', 'vatRate', 'kdvRate'], 0));

      setCart((prev) => {
        const existingIdx = prev.findIndex(
          (item) =>
            (stockVariantId > 0 && item.stockVariantId === stockVariantId) ||
            (barcode && item.barcode === barcode)
        );
        if (existingIdx >= 0) {
          return prev.map((item, idx) =>
            idx === existingIdx ? { ...item, quantity: Number(item.quantity) + 1 } : item
          );
        }

        return [
          ...prev,
          {
            key: `${stockVariantId || 'v'}-${Date.now()}-${Math.random()}`,
            stockVariantId,
            stockSubUnitId,
            name,
            barcode,
            unitName,
            quantity: 1,
            unitPrice: unitPrice > 0 ? unitPrice : 0,
            taxId: defaultTaxId,
            taxPercent: Number.isFinite(taxPercent) ? taxPercent : 0,
          },
        ];
      });
    },
    [taxes]
  );

  const handleBarcodeScanSubmit = async (e) => {
    e.preventDefault();
    const code = barcodeInput.trim();
    if (!code) return;

    setBarcodeLookingUp(true);
    try {
      const res = await api.bilsoftV5GetVariantByBarcode(code);
      const data = res?.data ?? res;
      const item = Array.isArray(data) ? data[0] : data;
      if (!item || (typeof item === 'object' && Object.keys(item).length === 0)) {
        showToast('error', `Barkod bulunamadı: ${code}`);
      } else {
        addVariantObjectToCart(item, code);
        showToast('success', `Sepete eklendi: ${pick(item, ['stockVariantName', 'name', 'stockName'], code)}`);
        setBarcodeInput('');
      }
    } catch (err) {
      showToast('error', err.message || `Barkod sorgulanamadı: ${code}`);
    } finally {
      setBarcodeLookingUp(false);
      barcodeInputRef.current?.focus();
    }
  };

  const cartTotals = useMemo(() => {
    let subTotal = 0;
    let totalTax = 0;
    for (const line of cart) {
      const qty = Math.max(0, Number(line.quantity) || 0);
      const price = Math.max(0, Number(line.unitPrice) || 0);
      const pct = Math.max(0, Number(line.taxPercent) || 0);
      const lineNet = qty * price;
      const lineTax = lineNet * (pct / 100);
      subTotal += lineNet;
      totalTax += lineTax;
    }
    return {
      subTotal,
      totalTax,
      grandTotal: subTotal + totalTax,
    };
  }, [cart]);

  const handleCreateSalesInvoice = async () => {
    const currentId = Number(selectedCurrentId);
    if (!currentId) {
      showToast('error', 'Lütfen bir cari seçin.');
      return;
    }
    if (cart.length === 0) {
      showToast('error', 'Sepette en az bir ürün olmalıdır.');
      return;
    }

    const defaultCurrencyId = Number(pick(currencies[0], ['currencyId', 'id'], 0));
    if (!defaultCurrencyId) {
      showToast('error', 'Para birimi (currencyId) listesi yüklenmedi. V5 oturumunu doğrulayıp yenileyin.');
      return;
    }

    const selectedCurrent = currents.find(
      (c) => Number(pick(c, ['currentId', 'id'], 0)) === currentId
    );
    const selectedSafe = safes.find(
      (s) => Number(pick(s, ['safeId', 'id'], 0)) === Number(selectedSafeId)
    );

    const isPurchaseInvoice = invoiceMode === 'PURCHASE';
    const v5InvoiceType = isPurchaseInvoice ? 2 : 1;
    const v5StatusId = isPurchaseInvoice ? 2 : 1;

    const nowIso = toIsoLocalDateTime();
    const finalDocNo = applyPrefixedDocumentNo(documentNo);
    const defaultTaxObj = taxes[0] || {};
    const fallbackTaxId = Number(pick(defaultTaxObj, ['taxId', 'id'], 0));
    const fallbackTaxName = String(pick(defaultTaxObj, ['name', 'taxName'], 'KDV'));
    const fallbackTaxTypeId = pick(defaultTaxObj, ['taxTypeId'], null);

    const payload = {
      mainCurrencyId: defaultCurrencyId,
      currencyId: defaultCurrencyId,
      invoiceType: v5InvoiceType,
      sourceOfferOrderId: null,
      statusId: v5StatusId,
      issueDate: nowIso,
      shipmentDate: nowIso,
      documentNo: finalDocNo,
      multiplier: 1,
      currentId,
      description: invoiceDescription.trim(),
      precision: 2,
      isExportRegistered: false,
      stoppage: {
        meadowPercent: 0,
        pastureDevelopmentFundPercent: 0,
        stockExchangePercent: 0,
        sgkPercent: 0,
      },
      payments: selectedSafeId
        ? [
            {
              id: null,
              paymentTypeId: 1,
              amount: Number(cartTotals.grandTotal.toFixed(2)),
              safeId: Number(selectedSafeId),
              safeName: String(pick(selectedSafe, ['name', 'safeName', 'title'], '')),
              bankAccountId: null,
              bankAccountName: null,
              dueDate: nowIso,
              description: isPurchaseInvoice ? 'Peşin alış/bozum ödemesi' : 'Peşin tahsilat',
            },
          ]
        : [],
      currents: selectedCurrent
        ? [
            {
              id: currentId,
              title: String(pick(selectedCurrent, ['title', 'name', 'unvan'], '')),
              code: String(pick(selectedCurrent, ['code', 'currentCode'], '')),
              taxNo: String(pick(selectedCurrent, ['taxNo', 'vergiNo'], '')),
              taxOffice: String(pick(selectedCurrent, ['taxOffice'], '')),
              taxOfficeId: null,
              groupName: String(pick(selectedCurrent, ['groupName', 'currentGroupName'], '')),
              authorised: String(pick(selectedCurrent, ['authorised'], '')),
              identifications: [],
              addresses: [],
              details: [],
            },
          ]
        : [],
      lines: cart.map((line) => {
        const lineTaxId = Number(line.taxId) || fallbackTaxId;
        return {
          id: null,
          name: line.name,
          barcode: line.barcode || '',
          sellerItemIdentification: '',
          buyerItemIdentification: '',
          description: '',
          note: '',
          quantity: Number(line.quantity) || 1,
          unitPrice: Number(line.unitPrice) || 0,
          multiplier: 1,
          stockSubUnitId: line.stockSubUnitId || null,
          stockSubUnitName: line.unitName || 'ADET',
          stockSubUnitUblCode: 'C62',
          unitName: line.unitName || 'ADET',
          currencyId: defaultCurrencyId,
          taxes: lineTaxId
            ? [
                {
                  id: null,
                  taxId: lineTaxId,
                  taxName: fallbackTaxName,
                  taxPercent: Number(line.taxPercent) || 0,
                  isIncluded: false,
                  taxTypeId: fallbackTaxTypeId !== null ? Number(fallbackTaxTypeId) : null,
                },
              ]
            : [],
          allowances: [],
          variants: [],
          stockTransaction:
            line.stockVariantId > 0
              ? {
                  id: null,
                  stockVariantId: line.stockVariantId,
                  stockSubUnitId: line.stockSubUnitId || 0,
                  stockLots: [],
                  stockShelves: [],
                }
              : null,
          lineEInvoices: [],
          medicineMedicalDevices: [],
        };
      }),
      additionalInformation: [],
      allowances: [],
      eInvoices: [],
      returnReferences: [],
      deliveryAddress: null,
      sgkInformation: null,
      kamuInformation: null,
    };

    setSubmittingInvoice(true);
    setCreatedInvoiceInfo(null);
    try {
      const res = await api.bilsoftV5CreateInvoice(payload);
      setCreatedInvoiceInfo(res);
      showToast(
        'success',
        `${isPurchaseInvoice ? 'Alış / Bozum' : 'Satış'} faturası kesildi! Evrak No: ${res?.data?.documentNo || finalDocNo} (Fatura ID: ${res?.data?.invoiceId ?? '-'})`
      );
      setCart([]);
      setInvoiceDescription('');
      setDocumentNo(applyPrefixedDocumentNo(''));
    } catch (err) {
      showToast('error', err.message || 'Satış faturası kesilemedi.');
    } finally {
      setSubmittingInvoice(false);
    }
  };

  // ==================== TAB 4 HANDLERS (RAPOR, KASA/BANKA & TCMB) ====================
  const loadBalances = useCallback(async () => {
    setBalancesLoading(true);
    try {
      const [cRes, sRes, bRes] = await Promise.all([
        api.bilsoftV5GetCurrentsWithBalance({}),
        api.bilsoftV5GetSafesWithBalance({}),
        api.bilsoftV5GetBankAccountsWithBalance({}),
      ]);
      setCurrentsWithBalance(extractList(cRes));
      setSafes(extractList(sRes));
      setBankAccounts(extractList(bRes));
    } catch (err) {
      showToast('error', err.message || 'Cari/Kasa/Banka bakiyeleri alınamadı.');
    } finally {
      setBalancesLoading(false);
    }
  }, [showToast]);

  const handleLoadEndOfDayReport = useCallback(async () => {
    setReportLoading(true);
    try {
      const res = await api.bilsoftV5GetEndOfDayReport({
        startDate: `${reportStartDate}T00:00:00`,
        endDate: `${reportEndDate}T23:59:59`,
      });
      setEndOfDayReport(res?.data ?? res);
    } catch (err) {
      showToast('error', err.message || 'Gün sonu raporu alınamadı.');
    } finally {
      setReportLoading(false);
    }
  }, [reportStartDate, reportEndDate, showToast]);

  useEffect(() => {
    if (subTab === 'reports-tcmb') {
      loadBalances();
      if (!tcmbData) loadTcmbRates(false);
    }
  }, [subTab, loadBalances, tcmbData, loadTcmbRates]);

  const handleExportReportCsv = () => {
    const rows = [];
    for (const s of safes) {
      rows.push([
        'KASA',
        pick(s, ['name', 'safeName', 'title'], '-'),
        pick(s, ['currencyCode', 'currency', 'paraBirimi'], 'TRY'),
        pick(s, ['balance', 'bakiye', 'netBalance'], 0),
      ]);
    }
    for (const b of bankAccounts) {
      rows.push([
        'BANKA',
        pick(b, ['name', 'accountName', 'bankName', 'title'], '-'),
        pick(b, ['currencyCode', 'currency', 'paraBirimi'], 'TRY'),
        pick(b, ['balance', 'bakiye', 'netBalance'], 0),
      ]);
    }
    for (const c of currentsWithBalance) {
      rows.push([
        'CARI',
        pick(c, ['title', 'name', 'unvan'], '-'),
        pick(c, ['currencyCode', 'currency', 'paraBirimi'], 'TRY'),
        pick(c, ['balance', 'bakiye', 'netBalance'], 0),
      ]);
    }
    for (const r of tcmbData?.rates || []) {
      rows.push([
        'TCMB_KUR',
        `${r.code} - ${r.name}`,
        `Birim: ${r.unit}`,
        `Alis: ${r.forexBuying ?? '-'} / Satis: ${r.forexSelling ?? '-'}`,
      ]);
    }
    downloadCsv(
      `bilsoft-v5-rapor-${reportStartDate}.csv`,
      ['Tip', 'Ad / Kalem', 'Birim / Doviz', 'Bakiye / Kur'],
      rows
    );
  };

  const categoryNameById = useMemo(() => {
    const map = {};
    for (const c of categories) {
      const id = pick(c, ['stockCategoryId', 'id', 'categoryId'], '');
      if (id !== '') {
        map[String(id)] = formatLookupLabel(c, ['stockCategoryName', 'categoryName'], 'Kategori', id);
      }
    }
    return map;
  }, [categories]);

  // stocks/list ve variants/with-balance verilerini stockId/id üzerinden birleştir
  const mergedInventory = useMemo(() => {
    const stocksById = new Map();
    for (const st of stocks) {
      const sid = pick(st, ['stockId', 'id'], '');
      if (sid !== '') stocksById.set(String(sid), st);
    }

    const variantsByStockId = new Map();
    for (const v of variantsWithBalance) {
      const sid = pick(v, ['stockId', 'parentStockId'], '');
      if (sid !== '') {
        const key = String(sid);
        if (!variantsByStockId.has(key)) variantsByStockId.set(key, []);
        variantsByStockId.get(key).push(v);
      }
    }

    const mergedStocks = stocks.map((st, idx) => {
      const stockId = pick(st, ['stockId', 'id'], idx);
      const matchedVariants = variantsByStockId.get(String(stockId)) || [];
      const firstVariant = matchedVariants[0] || null;

      const barcode =
        extractStockBarcode(st) ||
        matchedVariants.map(extractStockBarcode).find(Boolean) ||
        '';
      const category =
        extractStockCategory(st, categoryNameById) ||
        (firstVariant ? extractStockCategory(firstVariant, categoryNameById) : '') ||
        '';
      const sellPrice =
        extractStockSellPrice(st) ??
        matchedVariants.map(extractStockSellPrice).find((p) => p !== null) ??
        null;

      let balance = extractStockBalance(st);
      if (matchedVariants.length > 0) {
        const variantBalances = matchedVariants
          .map(extractStockBalance)
          .filter((b) => b !== null);
        if (variantBalances.length > 0) {
          balance = variantBalances.reduce((acc, n) => acc + n, 0);
        }
      }

      return {
        rowKey: `stock-${stockId}-${idx}`,
        id: stockId,
        code: extractStockCode(st) || (firstVariant ? extractStockCode(firstVariant) : ''),
        name: String(
          pick(st, ['stockName', 'name', 'title'], pick(firstVariant, ['stockName', 'stockVariantName', 'name'], '-'))
        ),
        barcode,
        category,
        sellPrice,
        balance,
        variantCount: matchedVariants.length,
        raw: st,
      };
    });

    const enrichedVariants = variantsWithBalance.map((v, idx) => {
      const stockId = pick(v, ['stockId', 'parentStockId'], '');
      const variantId = pick(v, ['stockVariantId', 'variantId', 'id'], idx);
      const parentStock = stockId !== '' ? stocksById.get(String(stockId)) : null;

      return {
        rowKey: `variant-${variantId}-${idx}`,
        id: variantId,
        code: extractStockCode(v) || (parentStock ? extractStockCode(parentStock) : ''),
        name: String(
          pick(v, ['stockVariantName', 'variantName', 'stockName', 'name'], pick(parentStock, ['stockName', 'name'], '-'))
        ),
        barcode: extractStockBarcode(v) || (parentStock ? extractStockBarcode(parentStock) : ''),
        category:
          extractStockCategory(v, categoryNameById) ||
          (parentStock ? extractStockCategory(parentStock, categoryNameById) : ''),
        sellPrice: extractStockSellPrice(v) ?? (parentStock ? extractStockSellPrice(parentStock) : null),
        balance: extractStockBalance(v) ?? (parentStock ? extractStockBalance(parentStock) : null),
        variantCount: 1,
        raw: v,
      };
    });

    return { mergedStocks, enrichedVariants };
  }, [stocks, variantsWithBalance, categoryNameById]);

  // Filtrelenmiş envanter ve TCMB listeleri
  const filteredInventory = useMemo(() => {
    const src =
      inventoryView === 'stocks'
        ? mergedInventory.mergedStocks
        : mergedInventory.enrichedVariants;
    const q = inventorySearch.trim().toLocaleLowerCase('tr-TR');
    if (!q) return src;
    return src.filter((row) =>
      `${row.id} ${row.code} ${row.name} ${row.barcode} ${row.category}`
        .toLocaleLowerCase('tr-TR')
        .includes(q)
    );
  }, [inventoryView, mergedInventory, inventorySearch]);

  const filteredTcmbRates = useMemo(() => {
    const list = tcmbData?.rates || [];
    const q = tcmbSearch.trim().toLocaleLowerCase('tr-TR');
    if (!q) return list;
    return list.filter(
      (r) =>
        (r.code || '').toLocaleLowerCase('tr-TR').includes(q) ||
        (r.name || '').toLocaleLowerCase('tr-TR').includes(q)
    );
  }, [tcmbData, tcmbSearch]);

  const reportPrimitives = useMemo(() => {
    if (!endOfDayReport || typeof endOfDayReport !== 'object' || Array.isArray(endOfDayReport)) {
      return [];
    }
    return Object.entries(endOfDayReport).filter(
      ([, v]) => v !== null && typeof v !== 'object'
    );
  }, [endOfDayReport]);

  return (
    <div className="space-y-5">
      {/* Üst Başlık ve V5 Bağlantı Durumu */}
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <div className="flex items-center gap-2.5">
            <h1 className="text-2xl font-extrabold tracking-tight text-[#010109]">
              Stok, Rapor &amp; Ayarlar
            </h1>
            <span
              className={`inline-flex items-center gap-1.5 px-2.5 py-0.5 rounded-full text-[11px] font-bold border ${
                isV5Connected
                  ? 'bg-[#ECFCF2] text-[#116130] border-[#1EA853]/30'
                  : 'bg-[#FFEFC7] text-[#A95308] border-[#FFA41B]/40'
              }`}
            >
              <Layers className="w-3 h-3" />
              {isV5Connected
                ? `V5 Bağlı${authState?.selectedBranchId ? ` • Şube #${authState.selectedBranchId}` : ''}`
                : 'V5 Oturum Bekliyor'}
            </span>
          </div>
          <p className="text-sm text-[#616371] mt-0.5">
            Bilsoft V5 oturum, POS/Banka ayarları, stok/barkod, cari satış ve bozum faturası, gün sonu raporu ve TCMB kurları.
          </p>
        </div>

        {/* Alt Sekme Anahtarı */}
        <div className="inline-flex flex-wrap items-center gap-1 bg-white p-1 rounded-xl border border-[#E4E4E7] shadow-sm">
          {SUB_TABS.map((t) => {
            const Icon = t.icon;
            const active = subTab === t.id;
            return (
              <button
                key={t.id}
                type="button"
                onClick={() => setSubTab(t.id)}
                className={`inline-flex items-center gap-1.5 px-3 py-2 rounded-lg text-xs font-bold transition ${
                  active
                    ? 'bg-[#023E8A] text-white shadow-sm'
                    : 'text-[#616371] hover:text-[#023E8A] hover:bg-[#E5F0FF]/50'
                }`}
              >
                <Icon className={`w-3.5 h-3.5 ${active ? 'text-[#FFD583]' : ''}`} />
                <span>{t.label}</span>
              </button>
            );
          })}
        </div>
      </div>

      {/* Toast Bildirimi */}
      {toast && (
        <div
          className={`flex items-center gap-2 px-4 py-3 rounded-xl border text-sm font-semibold shadow-sm ${
            toast.type === 'success'
              ? 'bg-[#ECFCF2] border-[#1EA853]/30 text-[#178541]'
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

      {/* ==================== SEKME 1: GİRİŞ & POS/BANKA AYARI ==================== */}
      {subTab === 'auth-pos' && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-5">
          {/* Sol: Bilsoft V5 Runtime Giriş / Çıkış */}
          <section className="lg:col-span-5 bs-card p-5 space-y-4">
            <div className="flex items-center justify-between pb-3 border-b border-[#E4E4E7]">
              <div>
                <h2 className="text-base font-extrabold text-[#010109]">
                  Bilsoft V5 Oturum Yönetimi
                </h2>
                <p className="text-xs text-[#616371]">
                  Kimlik bilgileri diske yazılmaz; yalnızca bellek içi oturumda kullanılır.
                </p>
              </div>
              <button
                type="button"
                onClick={handleV5QuickTest}
                disabled={authLoading}
                className="inline-flex items-center gap-1 px-2.5 py-1.5 rounded-lg bg-[#F3F3F4] hover:bg-[#E5F0FF]/60 border border-[#E4E4E7] text-xs font-bold text-[#010109]"
              >
                <Wifi className="w-3.5 h-3.5 text-[#023E8A]" />
                <span>Test</span>
              </button>
            </div>

            {authState && (
              <div className="bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl p-3.5 text-xs space-y-1.5">
                <div className="flex justify-between">
                  <span className="text-[#616371]">Durum</span>
                  <span className={`font-bold ${isV5Connected ? 'text-[#178541]' : 'text-[#E16F0B]'}`}>
                    {isV5Connected ? 'Canlı Bağlı' : 'Bağlı Değil'}
                  </span>
                </div>
                <div className="flex justify-between">
                  <span className="text-[#616371]">API Adresi</span>
                  <span className="font-mono text-[#010109]">{authState.baseUrl}</span>
                </div>
                <div className="flex justify-between">
                  <span className="text-[#616371]">Seçili Şube</span>
                  <span className="font-semibold text-[#010109]">
                    {authState.selectedBranchId
                      ? `#${authState.selectedBranchId}${authState.selectedBranchName ? ` (${authState.selectedBranchName})` : ''}`
                      : '-'}
                  </span>
                </div>
                {(authState.expiresAt || authState.tokenExpiresAtUtc) && (
                  <div className="flex justify-between">
                    <span className="text-[#616371]">Token Bitiş</span>
                    <span className="tabular-nums font-semibold text-[#010109]">
                      {new Date(authState.expiresAt || authState.tokenExpiresAtUtc).toLocaleTimeString('tr-TR')}
                    </span>
                  </div>
                )}
                <div className="pt-1 border-t border-[#E4E4E7] text-[11px] text-[#616371]">
                  {authState.statusMessage}
                </div>
              </div>
            )}

            <form onSubmit={(e) => handleV5Login(e, false)} className="space-y-3">
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                <div>
                  <label className="block text-xs font-bold text-[#616371] mb-1">
                    Vergi No / TCKN
                  </label>
                  <input
                    type="text"
                    value={loginForm.taxNo}
                    onChange={(e) => setLoginForm((p) => ({ ...p, taxNo: e.target.value }))}
                    placeholder="Firma vergi numarası"
                    className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-semibold text-[#010109]"
                  />
                </div>
                <div>
                  <label className="block text-xs font-bold text-[#616371] mb-1">
                    Şube ID (Opsiyonel)
                  </label>
                  <input
                    type="text"
                    value={loginForm.branchId}
                    onChange={(e) => setLoginForm((p) => ({ ...p, branchId: e.target.value }))}
                    placeholder="Boşsa ilk şube seçilir"
                    className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-semibold text-[#010109]"
                  />
                </div>
              </div>

              <div>
                <label className="block text-xs font-bold text-[#616371] mb-1">
                  Kullanıcı Adı / E-Posta
                </label>
                <input
                  type="text"
                  value={loginForm.username}
                  onChange={(e) => setLoginForm((p) => ({ ...p, username: e.target.value }))}
                  placeholder="Kullanıcı adı veya e-posta"
                  className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-semibold text-[#010109] focus:outline-none focus:bg-white focus:border-[#023E8A]"
                />
              </div>

              <div>
                <label className="block text-xs font-bold text-[#616371] mb-1">
                  Parola
                </label>
                <input
                  type="password"
                  value={loginForm.password}
                  onChange={(e) => setLoginForm((p) => ({ ...p, password: e.target.value }))}
                  placeholder="••••••••"
                  className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-semibold text-[#010109]"
                />
              </div>

              <div className="flex flex-wrap items-center gap-2 pt-1">
                <button
                  type="submit"
                  disabled={authLoading}
                  className="flex-1 inline-flex items-center justify-center gap-1.5 px-4 py-2.5 rounded-xl bg-[#023E8A] hover:bg-[#023374] text-white text-xs font-bold transition disabled:opacity-50"
                >
                  <LogIn className="w-3.5 h-3.5 text-[#FFD583]" />
                  <span>{authLoading ? 'Bağlanıyor...' : 'Giriş Yap / Token Yenile'}</span>
                </button>

                {isV5Connected && (
                  <button
                    type="button"
                    disabled={authLoading}
                    onClick={handleV5Logout}
                    className="inline-flex items-center gap-1.5 px-3.5 py-2.5 rounded-xl bg-[#F8D9DF] hover:bg-[#F8D9DF] border border-[#E73A41]/30 text-[#B91228] text-xs font-bold transition"
                  >
                    <LogOut className="w-3.5 h-3.5" />
                    <span>Çıkış</span>
                  </button>
                )}
              </div>
            </form>
          </section>

          {/* Sağ: POS / Banka Entegrasyon Profilleri CRUD */}
          <section className="lg:col-span-7 bs-card p-5 space-y-4">
            <div className="flex items-center justify-between pb-3 border-b border-[#E4E4E7]">
              <div>
                <h2 className="text-base font-extrabold text-[#010109]">
                  POS / Banka Entegrasyon Profilleri
                </h2>
                <p className="text-xs text-[#616371]">
                  Şifre ve secretKey alanları sunucuda DataProtection ile şifrelenir; GET yanıtlarında düz metin dönmez.
                </p>
              </div>
              <span className="inline-flex items-center gap-1 text-[11px] font-bold px-2.5 py-1 rounded-full bg-[#ECFCF2] text-[#178541] border border-[#1EA853]/30">
                <ShieldCheck className="w-3.5 h-3.5" />
                Şifreli Depolama
              </span>
            </div>

            <form onSubmit={handleSavePosProfile} className="space-y-3 bg-[#F3F3F4] p-4 rounded-xl border border-[#E4E4E7]">
              <div className="flex items-center justify-between">
                <span className="text-xs font-extrabold text-[#010109]">
                  {posForm.id ? `Profil Düzenle (#${posForm.id})` : 'Yeni POS / Banka Profili'}
                </span>
                {posForm.id && (
                  <button
                    type="button"
                    onClick={() => setPosForm(EMPTY_POS_FORM)}
                    className="text-xs font-bold text-[#616371] hover:text-[#010109]"
                  >
                    Yeni Kayda Dön
                  </button>
                )}
              </div>

              <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">Profil Adı *</label>
                  <input
                    type="text"
                    required
                    value={posForm.name}
                    onChange={(e) => setPosForm((p) => ({ ...p, name: e.target.value }))}
                    placeholder="Örn: Merkez Garanti POS"
                    className="w-full px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                  />
                </div>
                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">Entegrasyon Türü</label>
                  <select
                    value={posForm.providerType}
                    onChange={(e) => setPosForm((p) => ({ ...p, providerType: e.target.value }))}
                    className="w-full px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                  >
                    {PROVIDER_TYPES.map((pt) => (
                      <option key={pt} value={pt}>{pt}</option>
                    ))}
                  </select>
                </div>
                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">Banka Adı</label>
                  <input
                    type="text"
                    value={posForm.bankName}
                    onChange={(e) => setPosForm((p) => ({ ...p, bankName: e.target.value }))}
                    placeholder="Örn: Garanti BBVA"
                    className="w-full px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                  />
                </div>
              </div>

              <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
                <div className="sm:col-span-2">
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">Host / IP</label>
                  <input
                    type="text"
                    value={posForm.host}
                    onChange={(e) => setPosForm((p) => ({ ...p, host: e.target.value }))}
                    placeholder="Örn: 192.168.1.50 veya api.banka.com"
                    className="w-full px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                  />
                </div>
                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">Port</label>
                  <input
                    type="number"
                    min="1"
                    max="65535"
                    value={posForm.port}
                    onChange={(e) => setPosForm((p) => ({ ...p, port: e.target.value }))}
                    placeholder="Örn: 443"
                    className="w-full px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109] tabular-nums"
                  />
                </div>
              </div>

              <div className="grid grid-cols-1 sm:grid-cols-3 gap-3">
                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">Kullanıcı Adı</label>
                  <input
                    type="text"
                    value={posForm.username}
                    onChange={(e) => setPosForm((p) => ({ ...p, username: e.target.value }))}
                    className="w-full px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                  />
                </div>
                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">
                    Şifre {posForm.hasPassword && <span className="text-[#178541]">(Kayıtlı)</span>}
                  </label>
                  <input
                    type="password"
                    value={posForm.password}
                    onChange={(e) => setPosForm((p) => ({ ...p, password: e.target.value }))}
                    placeholder={posForm.hasPassword ? 'Değiştirmek için yazın' : '••••••••'}
                    className="w-full px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                  />
                </div>
                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">
                    Secret Key {posForm.hasSecretKey && <span className="text-[#178541]">(Kayıtlı)</span>}
                  </label>
                  <input
                    type="password"
                    value={posForm.secretKey}
                    onChange={(e) => setPosForm((p) => ({ ...p, secretKey: e.target.value }))}
                    placeholder={posForm.hasSecretKey ? 'Değiştirmek için yazın' : '••••••••'}
                    className="w-full px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                  />
                </div>
              </div>

              <div className="grid grid-cols-1 sm:grid-cols-3 gap-3 items-end">
                <div className="sm:col-span-2">
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">
                    Bilsoft V5 Banka Hesabı (bank-accounts/with-balance)
                  </label>
                  {bankAccounts.length > 0 ? (
                    <select
                      value={posForm.bilsoftBankAccountId}
                      onChange={(e) =>
                        setPosForm((p) => ({ ...p, bilsoftBankAccountId: e.target.value }))
                      }
                      className="w-full px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                    >
                      <option value="">-- Banka Hesabı Seçin (Opsiyonel) --</option>
                      {bankAccounts.map((b, idx) => {
                        const bId = pick(b, ['bankAccountId', 'id'], idx);
                        const bName = pick(b, ['name', 'accountName', 'bankName', 'title'], `Banka #${bId}`);
                        return (
                          <option key={bId} value={String(bId)}>
                            {bName} (ID: {bId})
                          </option>
                        );
                      })}
                    </select>
                  ) : (
                    <input
                      type="number"
                      value={posForm.bilsoftBankAccountId}
                      onChange={(e) =>
                        setPosForm((p) => ({ ...p, bilsoftBankAccountId: e.target.value }))
                      }
                      placeholder="Banka Hesap ID (V5 bağlıysa liste gelir)"
                      className="w-full px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                    />
                  )}
                </div>
                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">
                    Fatura Prefix
                  </label>
                  <input
                    type="text"
                    value={posForm.invoicePrefix}
                    onChange={(e) => setPosForm((p) => ({ ...p, invoicePrefix: e.target.value }))}
                    placeholder="SAT-"
                    className="w-full px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-mono font-bold text-[#010109]"
                  />
                </div>
              </div>

              <div className="flex flex-wrap items-center justify-between gap-3 pt-1">
                <div className="flex items-center gap-4 text-xs font-semibold text-[#010109]">
                  <label className="inline-flex items-center gap-1.5 cursor-pointer">
                    <input
                      type="checkbox"
                      checked={posForm.isActive}
                      onChange={(e) => setPosForm((p) => ({ ...p, isActive: e.target.checked }))}
                    />
                    <span>Aktif</span>
                  </label>
                  <label className="inline-flex items-center gap-1.5 cursor-pointer">
                    <input
                      type="checkbox"
                      checked={posForm.isDefault}
                      onChange={(e) => setPosForm((p) => ({ ...p, isDefault: e.target.checked }))}
                    />
                    <span>Varsayılan Profil</span>
                  </label>
                </div>

                <button
                  type="submit"
                  disabled={posSaving}
                  className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl bg-[#1EA853] hover:bg-[#178541] text-white text-xs font-bold transition disabled:opacity-50"
                >
                  <Plus className="w-3.5 h-3.5" />
                  <span>{posSaving ? 'Kaydediliyor...' : posForm.id ? 'Profili Güncelle' : 'Profil Ekle'}</span>
                </button>
              </div>
            </form>

            {posTestResult && (
              <div
                className={`rounded-xl border px-3.5 py-2.5 text-xs font-semibold ${
                  posTestResult.success
                    ? 'bg-[#ECFCF2] border-[#1EA853]/30 text-[#178541]'
                    : 'bg-[#FFF4D8] border-[#FFD583] text-[#A95308]'
                }`}
              >
                <strong>{posTestResult.profileName}:</strong> {posTestResult.message}
              </div>
            )}

            {/* Profil Listesi */}
            <div className="overflow-x-auto border border-[#E4E4E7] rounded-xl">
              <table className="w-full text-left border-collapse text-xs">
                <thead>
                  <tr className="bg-[#E5F0FF]/45 border-b border-[#E4E4E7] text-[11px] font-bold uppercase text-[#023E8A]">
                    <th className="py-2.5 px-3">Profil</th>
                    <th className="py-2.5 px-3">Tür / Banka</th>
                    <th className="py-2.5 px-3">Host:Port</th>
                    <th className="py-2.5 px-3">Prefix</th>
                    <th className="py-2.5 px-3">Gizli Alan</th>
                    <th className="py-2.5 px-3 text-right">İşlem</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#E4E4E7]">
                  {posProfiles.length === 0 ? (
                    <tr>
                      <td colSpan={6} className="py-6 text-center text-[#616371]">
                        Henüz kayıtlı POS/Banka profili yok.
                      </td>
                    </tr>
                  ) : (
                    posProfiles.map((p) => (
                      <tr key={p.id} className="even:bg-[#F3F3F4]/35 hover:bg-[#E5F0FF]/30 transition-colors">
                        <td className="py-2.5 px-3">
                          <div className="font-bold text-[#010109] flex items-center gap-1.5">
                            <span>{p.name}</span>
                            {p.isDefault && (
                              <span className="text-[10px] px-1.5 py-0.5 rounded bg-[#FFF4D8] text-[#A95308] border border-[#FFD583]">
                                Varsayılan
                              </span>
                            )}
                          </div>
                        </td>
                        <td className="py-2.5 px-3 text-[#616371]">
                          <span className="font-semibold text-[#010109]">{p.providerType}</span>
                          {p.bankName ? ` • ${p.bankName}` : ''}
                        </td>
                        <td className="py-2.5 px-3 font-mono text-[#616371]">
                          {p.host ? `${p.host}${p.port ? `:${p.port}` : ''}` : '-'}
                        </td>
                        <td className="py-2.5 px-3 font-mono font-bold text-[#010109]">
                          {p.invoicePrefix}
                        </td>
                        <td className="py-2.5 px-3">
                          <span className="text-[11px] text-[#616371]">
                            Şifre: {p.hasPassword ? 'Var' : 'Yok'} • Secret: {p.hasSecretKey ? 'Var' : 'Yok'}
                          </span>
                        </td>
                        <td className="py-2.5 px-3 text-right whitespace-nowrap space-x-1">
                          <button
                            type="button"
                            onClick={() => handleTestPosProfile(p.id)}
                            className="px-2 py-1 rounded-lg bg-[#F3F3F4] hover:bg-[#E5F0FF]/60 border border-[#E4E4E7] font-bold text-[#010109]"
                            title="Bağlantı testi"
                          >
                            Test
                          </button>
                          <button
                            type="button"
                            onClick={() => handleEditPosProfile(p)}
                            className="p-1.5 rounded-lg hover:bg-[#E5F0FF]/60 text-[#616371] hover:text-[#010109]"
                            title="Düzenle"
                          >
                            <Edit3 className="w-3.5 h-3.5 inline" />
                          </button>
                          <button
                            type="button"
                            onClick={() => handleDeletePosProfile(p.id)}
                            className="p-1.5 rounded-lg hover:bg-[#F8D9DF] text-[#616371] hover:text-[#B91228]"
                            title="Sil"
                          >
                            <Trash2 className="w-3.5 h-3.5 inline" />
                          </button>
                        </td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          </section>
        </div>
      )}

      {/* ==================== SEKME 2: ENVANTER & STOK EKLE ==================== */}
      {subTab === 'inventory' && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-5">
          {/* Sol: Yeni Stok Ekle Formu */}
          <section className="lg:col-span-5 bs-card p-5 space-y-4">
            <div className="flex items-center justify-between pb-3 border-b border-[#E4E4E7]">
              <div>
                <h2 className="text-base font-extrabold text-[#010109]">
                  Yeni Bilsoft V5 Stok Kartı
                </h2>
                <p className="text-xs text-[#616371]">
                  POST /api/bilsoft-v5/stocks?autoBarcode=true
                </p>
              </div>
              <button
                type="button"
                onClick={loadStockLookups}
                disabled={lookupsLoading}
                className="inline-flex items-center gap-1 px-2.5 py-1.5 rounded-lg bg-[#F3F3F4] border border-[#E4E4E7] text-xs font-bold text-[#010109]"
              >
                <RefreshCw className={`w-3.5 h-3.5 ${lookupsLoading ? 'animate-spin' : ''}`} />
                <span>Listeleri Yenile</span>
              </button>
            </div>

            <form onSubmit={handleCreateStock} className="space-y-3">
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">Ürün Adı *</label>
                  <input
                    type="text"
                    required
                    value={stockForm.name}
                    onChange={(e) => setStockForm((p) => ({ ...p, name: e.target.value }))}
                    placeholder="Örn: 22 Ayar Burma Bilezik"
                    className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-semibold text-[#010109]"
                  />
                </div>
                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">Stok Kodu</label>
                  <input
                    type="text"
                    value={stockForm.customCode}
                    onChange={(e) => setStockForm((p) => ({ ...p, customCode: e.target.value }))}
                    placeholder="Örn: KYM-V5-001"
                    className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-semibold text-[#010109]"
                  />
                </div>
              </div>

              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">Kategori</label>
                  <select
                    value={stockForm.categoryId}
                    onChange={(e) => setStockForm((p) => ({ ...p, categoryId: e.target.value }))}
                    className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-semibold text-[#010109]"
                  >
                    <option value="">-- Kategori Seç --</option>
                    {categories.map((c, idx) => {
                      const id = pick(c, ['stockCategoryId', 'id', 'categoryId'], idx);
                      return (
                        <option key={id} value={String(id)}>
                          {formatLookupLabel(c, ['stockCategoryName', 'categoryName'], 'Kategori', id)}
                        </option>
                      );
                    })}
                  </select>
                </div>

                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">Marka</label>
                  <select
                    value={stockForm.stockBrandId}
                    onChange={(e) => setStockForm((p) => ({ ...p, stockBrandId: e.target.value }))}
                    className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-semibold text-[#010109]"
                  >
                    <option value="">-- Marka Seç --</option>
                    {brands.map((b, idx) => {
                      const id = pick(b, ['stockBrandId', 'id', 'brandId'], idx);
                      return (
                        <option key={id} value={String(id)}>
                          {formatLookupLabel(b, ['stockBrandName', 'brandName'], 'Marka', id)}
                        </option>
                      );
                    })}
                  </select>
                </div>

                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">Stok Tipi</label>
                  <select
                    value={stockForm.stockTypeId}
                    onChange={(e) => setStockForm((p) => ({ ...p, stockTypeId: e.target.value }))}
                    className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-semibold text-[#010109]"
                  >
                    <option value="">-- Tip Seç --</option>
                    {stockTypes.map((t, idx) => {
                      const id = pick(t, ['stockTypeId', 'id', 'typeId'], idx);
                      return (
                        <option key={id} value={String(id)}>
                          {formatLookupLabel(t, ['stockTypeName', 'typeName'], 'Tip', id)}
                        </option>
                      );
                    })}
                  </select>
                </div>

                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">Birim</label>
                  <select
                    value={stockForm.stockUnitId}
                    onChange={(e) => setStockForm((p) => ({ ...p, stockUnitId: e.target.value }))}
                    className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-semibold text-[#010109]"
                  >
                    <option value="">-- Birim Seç --</option>
                    {units.map((u, idx) => {
                      const id = pick(u, ['stockUnitId', 'id', 'unitId'], idx);
                      return (
                        <option key={id} value={String(id)}>
                          {formatLookupLabel(u, ['stockUnitName', 'unitName', 'ublCode'], 'Birim', id)}
                        </option>
                      );
                    })}
                  </select>
                </div>

                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">Para Birimi</label>
                  <select
                    value={stockForm.currencyId}
                    onChange={(e) => setStockForm((p) => ({ ...p, currencyId: e.target.value }))}
                    className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-semibold text-[#010109]"
                  >
                    <option value="">-- Para Birimi Seç --</option>
                    {currencies.map((cur, idx) => {
                      const id = pick(cur, ['currencyId', 'id', 'dovizId', 'dovizTurId'], idx);
                      return (
                        <option key={id} value={String(id)}>
                          {formatCurrencyLabel(cur, id)}
                        </option>
                      );
                    })}
                  </select>
                </div>

                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">KDV / Vergi</label>
                  <div className="flex gap-2">
                    <select
                      value={stockForm.taxId}
                      onChange={(e) => {
                        const val = e.target.value;
                        const found = taxes.find(
                          (t) => String(pick(t, ['taxId', 'id', 'vergiId'], '')) === val
                        );
                        const detectedRate = found ? extractTaxRate(found) : null;
                        setStockForm((p) => ({
                          ...p,
                          taxId: val,
                          taxRate: detectedRate !== null ? String(detectedRate) : p.taxRate,
                        }));
                      }}
                      className="flex-1 px-2.5 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-semibold text-[#010109]"
                    >
                      <option value="">-- Vergi --</option>
                      {taxes.map((tx, idx) => {
                        const id = pick(tx, ['taxId', 'id', 'vergiId'], idx);
                        return (
                          <option key={id} value={String(id)}>
                            {formatTaxLabel(tx, id)}
                          </option>
                        );
                      })}
                    </select>
                    <input
                      type="number"
                      min="0"
                      max="100"
                      value={stockForm.taxRate}
                      onChange={(e) => setStockForm((p) => ({ ...p, taxRate: e.target.value }))}
                      className="w-16 px-2 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-bold text-center text-[#010109] tabular-nums"
                      title="KDV %"
                    />
                  </div>
                </div>
              </div>

              <div className="grid grid-cols-2 gap-3">
                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">Alış Fiyatı</label>
                  <input
                    type="number"
                    step="0.01"
                    min="0"
                    value={stockForm.purchasePrice}
                    onChange={(e) => setStockForm((p) => ({ ...p, purchasePrice: e.target.value }))}
                    className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-bold text-[#010109] tabular-nums"
                  />
                </div>
                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">Satış Fiyatı</label>
                  <input
                    type="number"
                    step="0.01"
                    min="0"
                    value={stockForm.sellPrice}
                    onChange={(e) => setStockForm((p) => ({ ...p, sellPrice: e.target.value }))}
                    className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-bold text-[#178541] tabular-nums"
                  />
                </div>
              </div>

              {/* Barkod Üretme */}
              <div className="bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl p-3 space-y-2">
                <div className="flex items-center justify-between gap-2">
                  <label className="text-[11px] font-bold text-[#616371]">Barkod (Opsiyonel)</label>
                  <button
                    type="button"
                    disabled={generatingBarcode}
                    onClick={handleGenerateBarcode}
                    className="inline-flex items-center gap-1 px-2.5 py-1 rounded-lg bg-[#FFF4D8] hover:bg-[#FEE2AB] border border-[#FFD583] text-[11px] font-bold text-[#A95308]"
                  >
                    <Barcode className="w-3.5 h-3.5" />
                    <span>{generatingBarcode ? 'Üretiliyor...' : 'Barkod Üret'}</span>
                  </button>
                </div>
                <input
                  type="text"
                  value={stockForm.barcode}
                  onChange={(e) => setStockForm((p) => ({ ...p, barcode: e.target.value }))}
                  placeholder="Boş bırakırsanız autoBarcode=true ile otomatik üretilir"
                  className="w-full px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-mono font-semibold text-[#010109]"
                />
                <label className="inline-flex items-center gap-2 text-xs font-semibold text-[#616371] cursor-pointer">
                  <input
                    type="checkbox"
                    checked={stockForm.autoBarcode}
                    onChange={(e) => setStockForm((p) => ({ ...p, autoBarcode: e.target.checked }))}
                  />
                  <span>Barkod boşsa kaydederken otomatik üret (autoBarcode=true)</span>
                </label>
              </div>

              <button
                type="submit"
                disabled={creatingStock}
                className="w-full py-2.5 px-4 rounded-xl bg-[#1EA853] hover:bg-[#178541] text-white text-xs font-extrabold flex items-center justify-center gap-2 transition disabled:opacity-50"
              >
                <Plus className="w-4 h-4" />
                <span>{creatingStock ? 'Stok Oluşturuluyor...' : 'Bilsoft V5 Stok Kartı Oluştur'}</span>
              </button>

              {createdStockInfo?.data && (
                <div className="bg-[#ECFCF2] border border-[#1EA853]/30 rounded-xl p-3 text-xs text-[#010109] space-y-1">
                  <div className="font-extrabold text-[#178541]">
                    Stok Eklendi: {createdStockInfo.data.name} (ID: {createdStockInfo.data.stockId})
                  </div>
                  {createdStockInfo.generatedBarcode && (
                    <div className="font-mono">Üretilen Barkod: {createdStockInfo.generatedBarcode}</div>
                  )}
                </div>
              )}
            </form>
          </section>

          {/* Sağ: V5 Stok & Varyant Bakiyeleri Listesi */}
          <section className="lg:col-span-7 bs-card p-5 space-y-4">
            <div className="flex flex-wrap items-center justify-between gap-3 pb-3 border-b border-[#E4E4E7]">
              <div className="inline-flex bg-[#F3F3F4] p-1 rounded-xl border border-[#E4E4E7] text-xs font-bold">
                <button
                  type="button"
                  onClick={() => setInventoryView('stocks')}
                  className={`px-3 py-1.5 rounded-lg ${
                    inventoryView === 'stocks' ? 'bg-[#023E8A] text-white' : 'text-[#616371]'
                  }`}
                >
                  Stok Listesi ({stocks.length})
                </button>
                <button
                  type="button"
                  onClick={() => setInventoryView('variants')}
                  className={`px-3 py-1.5 rounded-lg ${
                    inventoryView === 'variants' ? 'bg-[#023E8A] text-white' : 'text-[#616371]'
                  }`}
                >
                  Varyant Bakiyeleri ({variantsWithBalance.length})
                </button>
              </div>

              <div className="flex items-center gap-2">
                <div className="relative">
                  <Search className="w-3.5 h-3.5 text-[#616371] absolute left-2.5 top-2.5" />
                  <input
                    type="text"
                    value={inventorySearch}
                    onChange={(e) => setInventorySearch(e.target.value)}
                    placeholder="Ara..."
                    className="pl-8 pr-3 py-1.5 bg-[#F3F3F4] border border-[#E4E4E7] rounded-lg text-xs text-[#010109]"
                  />
                </div>
                <button
                  type="button"
                  onClick={loadInventoryData}
                  disabled={inventoryLoading}
                  className="p-2 rounded-lg bg-[#F3F3F4] border border-[#E4E4E7] text-[#616371] hover:text-[#010109]"
                >
                  <RefreshCw className={`w-3.5 h-3.5 ${inventoryLoading ? 'animate-spin' : ''}`} />
                </button>
              </div>
            </div>

            <div className="overflow-x-auto max-h-[540px] border border-[#E4E4E7] rounded-xl">
              <table className="w-full text-left border-collapse text-xs">
                <thead className="sticky top-0 bg-[#E5F0FF]/45 border-b border-[#E4E4E7] text-[11px] font-bold uppercase text-[#023E8A]">
                  <tr>
                    <th className="py-2.5 px-3">ID / Kod</th>
                    <th className="py-2.5 px-3">Ürün Adı</th>
                    <th className="py-2.5 px-3">Barkod</th>
                    <th className="py-2.5 px-3">Kategori</th>
                    <th className="py-2.5 px-3 text-right">Fiyat</th>
                    <th className="py-2.5 px-3 text-right">Bakiye</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#E4E4E7]">
                  {filteredInventory.length === 0 ? (
                    <tr>
                      <td colSpan={6} className="py-8 text-center text-[#616371]">
                        {inventoryLoading ? 'Yükleniyor...' : 'Kayıt bulunamadı (V5 oturumunun açık olduğundan emin olun).'}
                      </td>
                    </tr>
                  ) : (
                    filteredInventory.slice(0, 100).map((row) => (
                      <tr key={row.rowKey} className="even:bg-[#F3F3F4]/35 hover:bg-[#E5F0FF]/30 transition-colors">
                        <td className="py-2.5 px-3 font-mono text-[#616371] whitespace-nowrap">
                          #{row.id}{row.code ? ` • ${row.code}` : ''}
                        </td>
                        <td className="py-2.5 px-3 font-bold text-[#010109]">{row.name}</td>
                        <td className="py-2.5 px-3 font-mono text-[#616371]">
                          {row.barcode || '—'}
                        </td>
                        <td className="py-2.5 px-3 text-[#616371]">
                          {row.category || '—'}
                        </td>
                        <td className="py-2.5 px-3 text-right font-bold tabular-nums text-[#178541] whitespace-nowrap">
                          {row.sellPrice !== null ? `${formatPrice(row.sellPrice, 2)} ₺` : '—'}
                        </td>
                        <td className="py-2.5 px-3 text-right font-extrabold tabular-nums text-[#010109] whitespace-nowrap">
                          {row.balance !== null ? formatPrice(row.balance, 2) : '—'}
                        </td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          </section>
        </div>
      )}

      {/* ==================== SEKME 3: CARİ & BARKOD SATIŞ / ALIŞ-BOZUM ==================== */}
      {subTab === 'sales' && (
        <div className="space-y-4">
          {/* İşlem Türü Seçici: Satış (1/1) vs Alış / Bozum (2/2) */}
          <div className="bg-white rounded-2xl border border-[#E4E4E7] p-2 shadow-sm grid grid-cols-1 sm:grid-cols-2 gap-2">
            <button
              type="button"
              onClick={() => {
                setInvoiceMode('SALE');
                setDocumentNo(applyPrefixedDocumentNo('', activeInvoicePrefix));
                setCreatedInvoiceInfo(null);
              }}
              className={`px-4 py-2.5 rounded-xl border text-left transition ${
                invoiceMode === 'SALE'
                  ? 'bg-[#023E8A] text-white border-[#023E8A] shadow-sm'
                  : 'bg-[#F3F3F4] text-[#616371] border-transparent hover:text-[#010109]'
              }`}
            >
              <div className="text-xs font-extrabold">Satış Faturası (invoiceType: 1 • statusId: 1)</div>
              <div className={`text-[11px] mt-0.5 ${invoiceMode === 'SALE' ? 'text-white/80' : 'text-[#616371]'}`}>
                Müşteriye satış • Prefix: {activeInvoicePrefix}
              </div>
            </button>
            <button
              type="button"
              onClick={() => {
                setInvoiceMode('PURCHASE');
                setDocumentNo(applyPrefixedDocumentNo('', 'BZM-'));
                setCreatedInvoiceInfo(null);
              }}
              className={`px-4 py-2.5 rounded-xl border text-left transition ${
                invoiceMode === 'PURCHASE'
                  ? 'bg-[#F48220] text-white border-[#F48220] shadow-sm'
                  : 'bg-[#F3F3F4] text-[#616371] border-transparent hover:text-[#010109]'
              }`}
            >
              <div className="text-xs font-extrabold">Alış / Bozum Faturası (invoiceType: 2 • statusId: 2)</div>
              <div className={`text-[11px] mt-0.5 ${invoiceMode === 'PURCHASE' ? 'text-white/80' : 'text-[#616371]'}`}>
                Müşteriden alış / bozum • Prefix: BZM-
              </div>
            </button>
          </div>

          <div className="grid grid-cols-1 lg:grid-cols-12 gap-5">
            {/* Sol: Cari Seçimi, Belge No, Barkod Okuyucu & Sepet */}
            <div className="lg:col-span-8 space-y-4">
              {/* Cari + Belge No Kartı */}
              <section className="bs-card p-5 space-y-4">
                <div className="flex flex-wrap items-center justify-between gap-2 pb-3 border-b border-[#E4E4E7]">
                  <h2 className="text-base font-extrabold text-[#010109] flex items-center gap-2">
                    <Users className="w-4 h-4 text-[#023E8A]" />
                    <span>Cari Seçimi &amp; Belge Numarası</span>
                  </h2>
                  <div className="flex items-center gap-2">
                    <button
                      type="button"
                      onClick={() => setShowNewCurrentForm((v) => !v)}
                      className="inline-flex items-center gap-1 px-3 py-1.5 rounded-lg bg-[#FFF4D8] hover:bg-[#FEE2AB] border border-[#FFD583] text-xs font-bold text-[#A95308]"
                    >
                      <Plus className="w-3.5 h-3.5" />
                      <span>Yeni Cari Ekle</span>
                    </button>
                    <button
                      type="button"
                      onClick={loadSalesLookups}
                      className="p-1.5 rounded-lg bg-[#F3F3F4] border border-[#E4E4E7] text-[#616371]"
                      title="Listeleri yenile"
                    >
                      <RefreshCw className="w-3.5 h-3.5" />
                    </button>
                  </div>
                </div>

                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3.5">
                  <div>
                    <label className="block text-xs font-bold text-[#616371] mb-1">
                      Bilsoft V5 Cari (currents/selection-list)
                    </label>
                    <select
                      value={selectedCurrentId}
                      onChange={(e) => setSelectedCurrentId(e.target.value)}
                      className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-semibold text-[#010109]"
                    >
                      <option value="">-- Cari Seçin --</option>
                      {currents.map((c, idx) => {
                        const id = pick(c, ['currentId', 'id'], idx);
                        const title = pick(c, ['title', 'name', 'unvan'], `Cari #${id}`);
                        const code = pick(c, ['code', 'currentCode'], '');
                        return (
                          <option key={id} value={String(id)}>
                            {title}{code ? ` (${code})` : ''}
                          </option>
                        );
                      })}
                    </select>
                  </div>

                  <div>
                    <label className="block text-xs font-bold text-[#616371] mb-1">
                      Belge No (Aktif Prefix: <span className="font-mono text-[#A95308]">{currentTabPrefix}</span>)
                    </label>
                    <div className="flex gap-2">
                      <input
                        type="text"
                        value={documentNo}
                        onChange={(e) => setDocumentNo(e.target.value)}
                        className="flex-1 px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-mono font-bold text-[#010109]"
                      />
                      <button
                        type="button"
                        onClick={handleFetchDocumentNo}
                        className="px-3 py-2 rounded-xl bg-[#F3F3F4] hover:bg-[#E5F0FF]/60 border border-[#E4E4E7] text-xs font-bold text-[#010109] shrink-0"
                      >
                        No Getir
                      </button>
                    </div>
                  </div>
                </div>

                {/* Inline Yeni Cari Formu */}
                {showNewCurrentForm && (
                  <form
                    onSubmit={handleCreateCurrent}
                    className="bg-[#F3F3F4] border border-[#FFD583] rounded-xl p-4 space-y-3"
                  >
                    <div className="text-xs font-extrabold text-[#010109]">
                      Yeni Cari Kartı (POST /api/bilsoft-v5/currents)
                    </div>
                    <div className="grid grid-cols-1 sm:grid-cols-3 gap-2.5">
                      <input
                        type="text"
                        required
                        value={newCurrentForm.title}
                        onChange={(e) => setNewCurrentForm((p) => ({ ...p, title: e.target.value }))}
                        placeholder="Cari Ünvanı *"
                        className="px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                      />
                      <input
                        type="number"
                        required
                        min="1"
                        value={newCurrentForm.currentGroupId}
                        onChange={(e) =>
                          setNewCurrentForm((p) => ({ ...p, currentGroupId: e.target.value }))
                        }
                        placeholder="Cari Grup ID (currentGroupId) *"
                        className="px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                      />
                      <input
                        type="text"
                        value={newCurrentForm.currentGroupName}
                        onChange={(e) =>
                          setNewCurrentForm((p) => ({ ...p, currentGroupName: e.target.value }))
                        }
                        placeholder="Grup Adı (Opsiyonel)"
                        className="px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                      />
                      <input
                        type="text"
                        value={newCurrentForm.taxNo}
                        onChange={(e) => setNewCurrentForm((p) => ({ ...p, taxNo: e.target.value }))}
                        placeholder="Vergi / TCKN"
                        className="px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                      />
                      <input
                        type="text"
                        value={newCurrentForm.taxOffice}
                        onChange={(e) =>
                          setNewCurrentForm((p) => ({ ...p, taxOffice: e.target.value }))
                        }
                        placeholder="Vergi Dairesi"
                        className="px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                      />
                      <input
                        type="text"
                        value={newCurrentForm.phone}
                        onChange={(e) => setNewCurrentForm((p) => ({ ...p, phone: e.target.value }))}
                        placeholder="Telefon"
                        className="px-3 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                      />
                    </div>
                    <div className="flex justify-end gap-2">
                      <button
                        type="button"
                        onClick={() => setShowNewCurrentForm(false)}
                        className="px-3 py-1.5 rounded-lg border border-[#E4E4E7] bg-white text-xs font-semibold text-[#616371]"
                      >
                        İptal
                      </button>
                      <button
                        type="submit"
                        disabled={creatingCurrent}
                        className="px-4 py-1.5 rounded-lg bg-[#023E8A] text-white text-xs font-bold"
                      >
                        {creatingCurrent ? 'Kaydediliyor...' : 'Cari Oluştur'}
                      </button>
                    </div>
                  </form>
                )}
              </section>

              {/* Barkod Okuyucu & Sepet Kartı */}
              <section className="bs-card p-5 space-y-4">
                <form onSubmit={handleBarcodeScanSubmit} className="flex flex-wrap gap-2">
                  <div className="relative flex-1 min-w-[220px]">
                    <Barcode className="w-4 h-4 text-[#023E8A] absolute left-3 top-2.5" />
                    <input
                      ref={barcodeInputRef}
                      type="text"
                      value={barcodeInput}
                      onChange={(e) => setBarcodeInput(e.target.value)}
                      placeholder="Barkod okutun veya yazıp Enter'a basın..."
                      className="w-full pl-9 pr-3 py-2 bg-[#F3F3F4] border-2 border-[#E4E4E7] focus:border-[#023E8A] rounded-xl text-sm font-mono font-bold text-[#010109] focus:outline-none"
                    />
                  </div>
                  <button
                    type="submit"
                    disabled={barcodeLookingUp}
                    className="px-4 py-2 rounded-xl bg-[#023E8A] hover:bg-[#023374] text-white text-xs font-bold"
                  >
                    {barcodeLookingUp ? 'Aranıyor...' : 'Barkodla Ekle'}
                  </button>
                </form>

                {selectableVariants.length > 0 && (
                  <div className="flex items-center gap-2">
                    <select
                      defaultValue=""
                      onChange={(e) => {
                        const val = e.target.value;
                        if (!val) return;
                        const found = selectableVariants.find(
                          (v, i) => String(pick(v, ['stockVariantId', 'id'], i)) === val
                        );
                        if (found) addVariantObjectToCart(found);
                        e.target.value = '';
                      }}
                      className="flex-1 px-3 py-1.5 bg-[#F3F3F4] border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109]"
                    >
                      <option value="">+ Listeden hızlı varyant ekle (variants/selection-list)...</option>
                      {selectableVariants.slice(0, 80).map((v, idx) => {
                        const id = pick(v, ['stockVariantId', 'id'], idx);
                        const name = pick(v, ['stockVariantName', 'variantName', 'stockName', 'name'], `Varyant #${id}`);
                        const bc = pick(v, ['barcode'], '');
                        return (
                          <option key={`${id}-${idx}`} value={String(id)}>
                            {name}{bc ? ` [${bc}]` : ''}
                          </option>
                        );
                      })}
                    </select>
                  </div>
                )}

                {/* Sepet Tablosu */}
                <div className="overflow-x-auto border border-[#E4E4E7] rounded-xl">
                  <table className="w-full text-left border-collapse text-xs">
                    <thead>
                      <tr className="bg-[#E5F0FF]/45 border-b border-[#E4E4E7] text-[11px] font-bold uppercase text-[#023E8A]">
                        <th className="py-2.5 px-3">Ürün</th>
                        <th className="py-2.5 px-2 w-20 text-right">Miktar</th>
                        <th className="py-2.5 px-2 w-28 text-right">Birim Fiyat</th>
                        <th className="py-2.5 px-2 w-20 text-right">KDV %</th>
                        <th className="py-2.5 px-3 text-right">Tutar</th>
                        <th className="py-2.5 px-2"></th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-[#E4E4E7]">
                      {cart.length === 0 ? (
                        <tr>
                          <td colSpan={6} className="py-8 text-center text-[#616371]">
                            Sepet boş. Barkod okutun veya listeden ürün ekleyin.
                          </td>
                        </tr>
                      ) : (
                        cart.map((line) => {
                          const lineTotal =
                            (Number(line.quantity) || 0) *
                            (Number(line.unitPrice) || 0) *
                            (1 + (Number(line.taxPercent) || 0) / 100);
                          return (
                            <tr key={line.key} className="even:bg-[#F3F3F4]/35 hover:bg-[#E5F0FF]/30 transition-colors">
                              <td className="py-2.5 px-3">
                                <div className="font-bold text-[#010109]">{line.name}</div>
                                <div className="text-[11px] font-mono text-[#616371]">
                                  {line.barcode || `Varyant #${line.stockVariantId}`}
                                </div>
                              </td>
                              <td className="py-2 px-2">
                                <input
                                  type="number"
                                  step="0.01"
                                  min="0.01"
                                  value={line.quantity}
                                  onChange={(e) =>
                                    setCart((prev) =>
                                      prev.map((x) =>
                                        x.key === line.key ? { ...x, quantity: e.target.value } : x
                                      )
                                    )
                                  }
                                  className="w-full px-2 py-1 bg-white border border-[#E4E4E7] rounded text-right font-bold tabular-nums"
                                />
                              </td>
                              <td className="py-2 px-2">
                                <input
                                  type="number"
                                  step="0.01"
                                  min="0"
                                  value={line.unitPrice}
                                  onChange={(e) =>
                                    setCart((prev) =>
                                      prev.map((x) =>
                                        x.key === line.key ? { ...x, unitPrice: e.target.value } : x
                                      )
                                    )
                                  }
                                  className="w-full px-2 py-1 bg-white border border-[#E4E4E7] rounded text-right font-bold tabular-nums"
                                />
                              </td>
                              <td className="py-2 px-2">
                                <input
                                  type="number"
                                  step="1"
                                  min="0"
                                  max="100"
                                  value={line.taxPercent}
                                  onChange={(e) =>
                                    setCart((prev) =>
                                      prev.map((x) =>
                                        x.key === line.key ? { ...x, taxPercent: e.target.value } : x
                                      )
                                    )
                                  }
                                  className="w-full px-2 py-1 bg-white border border-[#E4E4E7] rounded text-right font-bold tabular-nums"
                                />
                              </td>
                              <td className="py-2.5 px-3 text-right font-extrabold tabular-nums text-[#010109]">
                                {formatPrice(lineTotal, 2)} ₺
                              </td>
                              <td className="py-2 px-2 text-right">
                                <button
                                  type="button"
                                  onClick={() =>
                                    setCart((prev) => prev.filter((x) => x.key !== line.key))
                                  }
                                  className="p-1 rounded hover:bg-[#F8D9DF] text-[#616371] hover:text-[#B91228]"
                                >
                                  <Trash2 className="w-3.5 h-3.5" />
                                </button>
                              </td>
                            </tr>
                          );
                        })
                      )}
                    </tbody>
                  </table>
                </div>
              </section>
            </div>

            {/* Sağ: Kasa Peşin Ödeme & Fatura Kes */}
            <div className="lg:col-span-4 space-y-4">
              <section className="bs-card p-5 space-y-4">
                <h2 className="text-base font-extrabold text-[#010109] pb-3 border-b border-[#E4E4E7]">
                  {invoiceMode === 'PURCHASE'
                    ? 'Peşin Bozum Ödemesi & Özet'
                    : 'Peşin Tahsilat & Fatura Özeti'}
                </h2>

                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">
                    Kasa Seçimi (safes/with-balance • Peşin paymentTypeId: 1)
                  </label>
                  <select
                    value={selectedSafeId}
                    onChange={(e) => setSelectedSafeId(e.target.value)}
                    className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-semibold text-[#010109]"
                  >
                    <option value="">-- Kasa Seçin (Peşin Kasa) --</option>
                    {safes.map((s, idx) => {
                      const id = pick(s, ['safeId', 'id'], idx);
                      const name = pick(s, ['name', 'safeName', 'title'], `Kasa #${id}`);
                      return (
                        <option key={id} value={String(id)}>
                          {name}
                        </option>
                      );
                    })}
                  </select>
                </div>

                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">
                    Açıklama
                  </label>
                  <input
                    type="text"
                    value={invoiceDescription}
                    onChange={(e) => setInvoiceDescription(e.target.value)}
                    placeholder="Opsiyonel fatura notu"
                    className="w-full px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs"
                  />
                </div>

                <div className="space-y-2 pt-3 border-t border-[#E4E4E7] text-sm tabular-nums">
                  <div className="flex justify-between text-[#616371]">
                    <span>Ara Toplam</span>
                    <span className="font-bold text-[#010109]">
                      {formatPrice(cartTotals.subTotal, 2)} ₺
                    </span>
                  </div>
                  <div className="flex justify-between text-[#616371]">
                    <span>Toplam KDV</span>
                    <span className="font-bold text-[#010109]">
                      {formatPrice(cartTotals.totalTax, 2)} ₺
                    </span>
                  </div>
                  <div className="flex justify-between items-baseline pt-2 border-t border-[#E4E4E7]">
                    <span className="font-extrabold text-[#010109]">
                      {invoiceMode === 'PURCHASE' ? 'Ödenecek Toplam' : 'Genel Toplam'}
                    </span>
                    <span
                      className={`text-2xl font-black ${
                        invoiceMode === 'PURCHASE' ? 'text-[#E16F0B]' : 'text-[#178541]'
                      }`}
                    >
                      {formatPrice(cartTotals.grandTotal, 2)} ₺
                    </span>
                  </div>
                </div>

                <button
                  type="button"
                  disabled={submittingInvoice || cart.length === 0}
                  onClick={handleCreateSalesInvoice}
                  className={`w-full py-3 px-4 rounded-xl text-white text-sm font-extrabold flex items-center justify-center gap-2 transition disabled:opacity-50 ${
                    invoiceMode === 'PURCHASE'
                      ? 'bg-[#F48220] hover:bg-[#E16F0B]'
                      : 'bg-[#1EA853] hover:bg-[#178541]'
                  }`}
                >
                  <Send className="w-4 h-4" />
                  <span>
                    {submittingInvoice
                      ? 'Fatura Kesiliyor...'
                      : invoiceMode === 'PURCHASE'
                      ? 'Alış / Bozum Faturası Kes (V5)'
                      : 'Satış Faturası Kes (V5)'}
                  </span>
                </button>

                {createdInvoiceInfo?.data && (
                  <div className="bg-[#ECFCF2] border border-[#1EA853]/30 rounded-xl p-3 text-xs space-y-1">
                    <div className="font-extrabold text-[#178541]">
                      Fatura Kesildi • ID: {createdInvoiceInfo.data.invoiceId}
                    </div>
                    <div className="font-mono text-[#010109]">
                      Evrak No: {createdInvoiceInfo.data.documentNo} • Fiş: {createdInvoiceInfo.data.receiptNo}
                    </div>
                  </div>
                )}
              </section>
            </div>
          </div>
        </div>
      )}

      {/* ==================== SEKME 4: RAPOR, KASA/BANKA & TCMB ==================== */}
      {subTab === 'reports-tcmb' && (
        <div className="space-y-5">
          {/* Üst Araç Çubuğu: Gün Sonu Raporu + Yazdır + CSV */}
          <section className="bs-card p-5 space-y-4">
            <div className="flex flex-wrap items-end justify-between gap-3">
              <div className="flex flex-wrap items-end gap-3">
                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">
                    Başlangıç Tarihi
                  </label>
                  <input
                    type="date"
                    value={reportStartDate}
                    onChange={(e) => setReportStartDate(e.target.value)}
                    className="px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-bold text-[#010109]"
                  />
                </div>
                <div>
                  <label className="block text-[11px] font-bold text-[#616371] mb-1">
                    Bitiş Tarihi
                  </label>
                  <input
                    type="date"
                    value={reportEndDate}
                    onChange={(e) => setReportEndDate(e.target.value)}
                    className="px-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs font-bold text-[#010109]"
                  />
                </div>
                <button
                  type="button"
                  disabled={reportLoading}
                  onClick={handleLoadEndOfDayReport}
                  className="inline-flex items-center gap-1.5 px-4 py-2 rounded-xl bg-[#023E8A] hover:bg-[#023374] text-white text-xs font-bold"
                >
                  <FileSpreadsheet className="w-3.5 h-3.5 text-[#FFD583]" />
                  <span>{reportLoading ? 'Yükleniyor...' : 'Gün Sonu Raporunu Getir'}</span>
                </button>
              </div>

              <div className="flex items-center gap-2">
                <button
                  type="button"
                  onClick={loadBalances}
                  disabled={balancesLoading}
                  className="inline-flex items-center gap-1.5 px-3 py-2 rounded-xl bg-[#F3F3F4] border border-[#E4E4E7] text-xs font-bold text-[#010109]"
                >
                  <RefreshCw className={`w-3.5 h-3.5 ${balancesLoading ? 'animate-spin' : ''}`} />
                  <span>Bakiyeleri Yenile</span>
                </button>
                <button
                  type="button"
                  onClick={() => window.print()}
                  className="inline-flex items-center gap-1.5 px-3 py-2 rounded-xl bg-white hover:bg-[#E5F0FF]/60 border border-[#E4E4E7] text-xs font-bold text-[#023E8A] transition"
                >
                  <Printer className="w-3.5 h-3.5" />
                  <span>Yazdır</span>
                </button>
                <button
                  type="button"
                  onClick={handleExportReportCsv}
                  className="inline-flex items-center gap-1.5 px-3 py-2 rounded-xl bg-[#F48220] hover:bg-[#E16F0B] text-white text-xs font-bold"
                >
                  <Download className="w-3.5 h-3.5" />
                  <span>CSV İndir</span>
                </button>
              </div>
            </div>

            {endOfDayReport && (
              <div className="pt-2 border-t border-[#E4E4E7] space-y-3">
                {reportPrimitives.length > 0 ? (
                  <div className="grid grid-cols-2 sm:grid-cols-4 gap-3">
                    {reportPrimitives.map(([k, v]) => (
                      <div key={k} className="bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl p-3">
                        <div className="text-[11px] font-bold text-[#616371] truncate">{k}</div>
                        <div className="text-sm font-extrabold text-[#010109] tabular-nums mt-0.5">
                          {typeof v === 'number' ? formatPrice(v, 2) : String(v)}
                        </div>
                      </div>
                    ))}
                  </div>
                ) : (
                  <pre className="bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl p-3 text-[11px] font-mono overflow-x-auto max-h-56 text-[#010109]">
                    {JSON.stringify(endOfDayReport, null, 2)}
                  </pre>
                )}
              </div>
            )}
          </section>

          {/* 3 Bakiye Tablosu (Kasa, Banka, Cari) */}
          <div className="grid grid-cols-1 lg:grid-cols-3 gap-4">
            {/* Kasalar */}
            <section className="bs-card p-4 space-y-3">
              <h3 className="text-sm font-extrabold text-[#010109] flex items-center gap-2">
                <Landmark className="w-4 h-4 text-[#023E8A]" />
                <span>Kasa Bakiyeleri ({safes.length})</span>
              </h3>
              <div className="overflow-x-auto max-h-60">
                <table className="w-full text-xs">
                  <tbody className="divide-y divide-[#E4E4E7]">
                    {safes.length === 0 ? (
                      <tr><td className="py-4 text-[#616371]">Kasa kaydı yok.</td></tr>
                    ) : (
                      safes.map((s, idx) => (
                        <tr key={idx}>
                          <td className="py-2 font-semibold text-[#010109]">
                            {pick(s, ['name', 'safeName', 'title'], `Kasa #${idx + 1}`)}
                          </td>
                          <td className="py-2 text-right font-bold tabular-nums text-[#178541]">
                            {formatPrice(Number(pick(s, ['balance', 'bakiye', 'netBalance'], 0)), 2)}
                          </td>
                        </tr>
                      ))
                    )}
                  </tbody>
                </table>
              </div>
            </section>

            {/* Banka Hesapları */}
            <section className="bs-card p-4 space-y-3">
              <h3 className="text-sm font-extrabold text-[#010109] flex items-center gap-2">
                <Building2 className="w-4 h-4 text-[#023E8A]" />
                <span>Banka Bakiyeleri ({bankAccounts.length})</span>
              </h3>
              <div className="overflow-x-auto max-h-60">
                <table className="w-full text-xs">
                  <tbody className="divide-y divide-[#E4E4E7]">
                    {bankAccounts.length === 0 ? (
                      <tr><td className="py-4 text-[#616371]">Banka hesabı yok.</td></tr>
                    ) : (
                      bankAccounts.map((b, idx) => (
                        <tr key={idx}>
                          <td className="py-2 font-semibold text-[#010109]">
                            {pick(b, ['name', 'accountName', 'bankName', 'title'], `Banka #${idx + 1}`)}
                          </td>
                          <td className="py-2 text-right font-bold tabular-nums text-[#010109]">
                            {formatPrice(Number(pick(b, ['balance', 'bakiye', 'netBalance'], 0)), 2)}
                          </td>
                        </tr>
                      ))
                    )}
                  </tbody>
                </table>
              </div>
            </section>

            {/* Cari Bakiyeleri */}
            <section className="bs-card p-4 space-y-3">
              <h3 className="text-sm font-extrabold text-[#010109] flex items-center gap-2">
                <Users className="w-4 h-4 text-[#023E8A]" />
                <span>Cari Bakiyeleri ({currentsWithBalance.length})</span>
              </h3>
              <div className="overflow-x-auto max-h-60">
                <table className="w-full text-xs">
                  <tbody className="divide-y divide-[#E4E4E7]">
                    {currentsWithBalance.length === 0 ? (
                      <tr><td className="py-4 text-[#616371]">Cari bakiye kaydı yok.</td></tr>
                    ) : (
                      currentsWithBalance.slice(0, 50).map((c, idx) => {
                        const bal = Number(pick(c, ['balance', 'bakiye', 'netBalance'], 0));
                        return (
                          <tr key={idx}>
                            <td className="py-2 font-semibold text-[#010109] truncate max-w-[160px]">
                              {pick(c, ['title', 'name', 'unvan'], `Cari #${idx + 1}`)}
                            </td>
                            <td
                              className={`py-2 text-right font-bold tabular-nums ${
                                bal >= 0 ? 'text-[#178541]' : 'text-[#B91228]'
                              }`}
                            >
                              {formatPrice(bal, 2)}
                            </td>
                          </tr>
                        );
                      })
                    )}
                  </tbody>
                </table>
              </div>
            </section>
          </div>

          {/* TCMB Güncel Kurları Tablosu */}
          <section className="bs-card p-5 space-y-4">
            <div className="flex flex-wrap items-center justify-between gap-3 pb-3 border-b border-[#E4E4E7]">
              <div>
                <h2 className="text-base font-extrabold text-[#010109] flex items-center gap-2">
                  <Globe className="w-4 h-4 text-[#023E8A]" />
                  <span>TCMB Güncel Döviz Kurları</span>
                  {tcmbData?.bulletinDate && (
                    <span className="text-[11px] font-bold px-2 py-0.5 rounded-full bg-[#F3F3F4] border border-[#E4E4E7] text-[#616371]">
                      Bülten: {tcmbData.bulletinDate}
                    </span>
                  )}
                </h2>
                <p className="text-xs text-[#616371]">
                  Kaynak: tcmb.gov.tr/kurlar/today.xml (15 dakika sunucu önbellekli)
                </p>
              </div>

              <div className="flex items-center gap-2">
                <input
                  type="text"
                  value={tcmbSearch}
                  onChange={(e) => setTcmbSearch(e.target.value)}
                  placeholder="Kur ara (USD, EUR...)"
                  className="px-3 py-1.5 bg-[#F3F3F4] border border-[#E4E4E7] rounded-lg text-xs text-[#010109]"
                />
                <button
                  type="button"
                  disabled={tcmbLoading}
                  onClick={() => loadTcmbRates(true)}
                  className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-[#F3F3F4] hover:bg-[#E5F0FF]/60 border border-[#E4E4E7] text-xs font-bold text-[#010109]"
                >
                  <RefreshCw className={`w-3.5 h-3.5 ${tcmbLoading ? 'animate-spin' : ''}`} />
                  <span>Yenile</span>
                </button>
              </div>
            </div>

            {tcmbData?.errorMessage && (
              <div className="bg-[#FFF4D8] border border-[#FFD583] rounded-xl px-3.5 py-2.5 text-xs font-semibold text-[#A95308]">
                {tcmbData.errorMessage}
              </div>
            )}

            <div className="overflow-x-auto border border-[#E4E4E7] rounded-xl">
              <table className="w-full text-left border-collapse text-xs">
                <thead>
                  <tr className="bg-[#E5F0FF]/45 border-b border-[#E4E4E7] text-[11px] font-bold uppercase text-[#023E8A]">
                    <th className="py-2.5 px-3">Kod</th>
                    <th className="py-2.5 px-3">Döviz Cinsi</th>
                    <th className="py-2.5 px-3 text-right">Birim</th>
                    <th className="py-2.5 px-3 text-right">Döviz Alış</th>
                    <th className="py-2.5 px-3 text-right">Döviz Satış</th>
                    <th className="py-2.5 px-3 text-right">Efektif Alış</th>
                    <th className="py-2.5 px-3 text-right">Efektif Satış</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-[#E4E4E7] tabular-nums">
                  {filteredTcmbRates.length === 0 ? (
                    <tr>
                      <td colSpan={7} className="py-8 text-center text-[#616371]">
                        {tcmbLoading ? 'TCMB kurları yükleniyor...' : 'Gösterilecek TCMB kur kaydı yok.'}
                      </td>
                    </tr>
                  ) : (
                    filteredTcmbRates.map((r) => (
                      <tr key={r.code} className="even:bg-[#F3F3F4]/35 hover:bg-[#E5F0FF]/30 transition-colors">
                        <td className="py-2.5 px-3 font-mono font-extrabold text-[#010109]">{r.code}</td>
                        <td className="py-2.5 px-3 font-semibold text-[#010109]">{r.name}</td>
                        <td className="py-2.5 px-3 text-right text-[#616371]">{r.unit}</td>
                        <td className="py-2.5 px-3 text-right font-bold text-[#010109]">
                          {r.forexBuying != null ? formatPrice(r.forexBuying, 4) : '-'}
                        </td>
                        <td className="py-2.5 px-3 text-right font-bold text-[#178541]">
                          {r.forexSelling != null ? formatPrice(r.forexSelling, 4) : '-'}
                        </td>
                        <td className="py-2.5 px-3 text-right text-[#616371]">
                          {r.banknoteBuying != null ? formatPrice(r.banknoteBuying, 4) : '-'}
                        </td>
                        <td className="py-2.5 px-3 text-right text-[#616371]">
                          {r.banknoteSelling != null ? formatPrice(r.banknoteSelling, 4) : '-'}
                        </td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          </section>
        </div>
      )}
    </div>
  );
}
