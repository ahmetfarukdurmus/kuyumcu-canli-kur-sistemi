const API_BASE = import.meta.env.VITE_API_BASE_URL || '';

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
    } catch {
      // ignore non-json error body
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
};
