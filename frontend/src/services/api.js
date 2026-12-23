const API_BASE = import.meta.env.VITE_API_BASE_URL || '';

let bilsoftV5UnauthorizedHandler = null;

export function setOnBilsoftV5Unauthorized(handler) {
  bilsoftV5UnauthorizedHandler = typeof handler === 'function' ? handler : null;
}

async function request(path, options = {}) {
  const response = await fetch(`${API_BASE}${path}`, {
    headers: {
      'Content-Type': 'application/json',
      ...(options.headers || {}),
    },
    ...options,
  });

  if (!response.ok) {
    let errorMessage = `İstek başarısız oldu (HTTP ${response.status})`;
    try {
      const errBody = await response.json();
      if (errBody?.message) errorMessage = errBody.message;
      else if (errBody?.error?.message) errorMessage = errBody.error.message;
    } catch {
      // ignore non-json error body
    }

    if (
      response.status === 401 &&
      path.startsWith('/api/bilsoft-v5/') &&
      !path.startsWith('/api/bilsoft-v5/auth/login') &&
      !path.startsWith('/api/bilsoft-v5/status')
    ) {
      bilsoftV5UnauthorizedHandler?.(errorMessage);
    }

    throw new Error(errorMessage);
  }

  if (response.status === 204) return null;
  return response.json();
}

export const api = {
  getLiveRates: () => request('/api/rates/live'),
  getRateByCode: (code) => request(`/api/rates/${encodeURIComponent(code)}`),
  getRateHistory: (code, range = '24h') =>
    request(`/api/rates/${encodeURIComponent(code)}/history?range=${encodeURIComponent(range)}`),

  getAdminMargins: () => request('/api/admin/margins'),
  updateMargin: (itemId, payload) =>
    request(`/api/admin/margins/${itemId}`, {
      method: 'PUT',
      body: JSON.stringify(payload),
    }),
  bulkUpdateMargins: (items) =>
    request('/api/admin/margins/bulk', {
      method: 'PUT',
      body: JSON.stringify(items),
    }),

  getDataSources: () => request('/api/admin/sources'),
  toggleSimulation: (enabled) =>
    request('/api/admin/sources/simulation', {
      method: 'POST',
      body: JSON.stringify({ enabled }),
    }),
  switchDataSource: (preferredSourceId, resetCircuitBreakers = true) =>
    request('/api/admin/sources/switch', {
      method: 'POST',
      body: JSON.stringify({ preferredSourceId, resetCircuitBreakers }),
    }),
  toggleDataSourceActive: (sourceId) =>
    request(`/api/admin/sources/${sourceId}/toggle`, {
      method: 'PATCH',
    }),

  // Bilsoft V5 Ön Muhasebe + Has Analiz + Tezgah POS (aktif tüm akış V5 üzerinde)
  getBilsoftStatus: () => request('/api/bilsoft-v5/status'),
  getBilsoftStocks: () => request('/api/bilsoft-v5/pos/stocks'),
  getBilsoftInvoices: () => request('/api/bilsoft-v5/invoices'),
  getHasAnalysis: () => request('/api/bilsoft-v5/has-analysis'),
  lockPosRate: () =>
    request('/api/bilsoft-v5/pos/lock-rate', {
      method: 'POST',
    }),
  checkoutPos: async (payload) => {
    const response = await fetch(`${API_BASE}/api/bilsoft-v5/pos/checkout`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(payload),
    });
    let data = null;
    try {
      data = await response.json();
    } catch {
      // ignore non-json error body
    }
    if (response.status === 401) {
      bilsoftV5UnauthorizedHandler?.(data?.message || 'Bilsoft V5 oturumu açık değil (401).');
    }
    if (!response.ok && !data?.blockedByLossGuard) {
      let msg = data?.message || data?.error?.message || data?.title;
      if (!msg && data?.errors && typeof data.errors === 'object') {
        const parts = Object.values(data.errors).flat().filter(Boolean);
        if (parts.length > 0) msg = parts.join(' ');
      }
      throw new Error(msg || `İşlem başarısız (HTTP ${response.status})`);
    }
    return data;
  },

  // TCMB Günlük Kurlar
  tcmbGetRates: (forceRefresh = false) =>
    request(forceRefresh ? '/api/tcmb/rates?forceRefresh=true' : '/api/tcmb/rates'),

  // POS / Banka Entegrasyon Ayarları
  posSettingsList: () => request('/api/pos-settings'),
  posSettingsCreate: (payload) =>
    request('/api/pos-settings', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  posSettingsUpdate: (id, payload) =>
    request(`/api/pos-settings/${id}`, {
      method: 'PUT',
      body: JSON.stringify(payload),
    }),
  posSettingsDelete: (id) =>
    request(`/api/pos-settings/${id}`, {
      method: 'DELETE',
    }),
  posSettingsTest: (id) =>
    request(`/api/pos-settings/${id}/test`, {
      method: 'POST',
    }),

  // Bilsoft V5 (grandv2api.bilsoft.com)
  bilsoftV5Status: () => request('/api/bilsoft-v5/status'),
  bilsoftV5Test: () => request('/api/bilsoft-v5/test'),
  bilsoftV5Login: (payload = {}) =>
    request('/api/bilsoft-v5/auth/login', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5Logout: () =>
    request('/api/bilsoft-v5/auth/logout', {
      method: 'POST',
    }),
  bilsoftV5GetStocks: (payload = {}) =>
    request('/api/bilsoft-v5/stocks/list', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5CreateStock: (payload, { autoBarcode = true, barcodeType = null } = {}) => {
    const params = new URLSearchParams();
    params.set('autoBarcode', String(Boolean(autoBarcode)));
    if (barcodeType !== null && barcodeType !== undefined && barcodeType !== '') {
      params.set('barcodeType', String(barcodeType));
    }
    return request(`/api/bilsoft-v5/stocks?${params.toString()}`, {
      method: 'POST',
      body: JSON.stringify(payload),
    });
  },
  bilsoftV5GetStockForm: (stockId) => request(`/api/bilsoft-v5/stocks/${stockId}/form`),
  bilsoftV5UpdateStockForm: (stockId, payload) =>
    request(`/api/bilsoft-v5/stocks/${stockId}/form`, {
      method: 'PUT',
      body: JSON.stringify(payload),
    }),
  bilsoftV5GetStockCategories: (payload = {}) =>
    request('/api/bilsoft-v5/stock-categories', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5GetStockBrands: (payload = {}) =>
    request('/api/bilsoft-v5/stock-brands', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5GetStockTypes: (payload = {}) =>
    request('/api/bilsoft-v5/stock-types', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5GetStockUnits: (payload = {}) =>
    request('/api/bilsoft-v5/stock-units', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5GetCurrencies: (payload = {}) =>
    request('/api/bilsoft-v5/currencies', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5GetTaxes: (payload = {}) =>
    request('/api/bilsoft-v5/taxes', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5GenerateBarcode: (barcodeType = null) =>
    request(
      barcodeType !== null && barcodeType !== undefined && barcodeType !== ''
        ? `/api/bilsoft-v5/barcodes/generate?barcodeType=${encodeURIComponent(barcodeType)}`
        : '/api/bilsoft-v5/barcodes/generate'
    ),
  bilsoftV5GetVariantByBarcode: (barcode, branchIds = null) =>
    request('/api/bilsoft-v5/variants/by-barcode', {
      method: 'POST',
      body: JSON.stringify(
        Array.isArray(branchIds) && branchIds.length > 0 ? { barcode, branchIds } : { barcode }
      ),
    }),
  bilsoftV5GetVariantSelectionList: (payload = {}) =>
    request('/api/bilsoft-v5/variants/selection-list', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5GetVariantsWithBalance: (payload = {}) =>
    request('/api/bilsoft-v5/variants/with-balance', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5GetCurrentSelectionList: (payload = {}) =>
    request('/api/bilsoft-v5/currents/selection-list', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5GetCurrentsWithBalance: (payload = {}) =>
    request('/api/bilsoft-v5/currents/with-balance', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5CreateCurrent: (payload) =>
    request('/api/bilsoft-v5/currents', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5GetSafesWithBalance: (payload = {}) =>
    request('/api/bilsoft-v5/safes/with-balance', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5GetBankAccountsWithBalance: (payload = {}) =>
    request('/api/bilsoft-v5/bank-accounts/with-balance', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5GetInvoiceDocumentNo: (payload = {}) =>
    request('/api/bilsoft-v5/invoices/document-no', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5CreateInvoice: (payload) =>
    request('/api/bilsoft-v5/invoices', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  bilsoftV5GetEndOfDayReport: (payload = {}) =>
    request('/api/bilsoft-v5/reports/end-of-day', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
};
