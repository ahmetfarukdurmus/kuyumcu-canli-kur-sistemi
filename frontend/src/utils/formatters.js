export const CATEGORY_META = {
  ALL: { key: 'ALL', label: 'Tümü' },
  HAS_KURESEL: { key: 'HAS_KURESEL', label: 'Has & Küresel' },
  SARRAFIYE: { key: 'SARRAFIYE', label: 'Sarrafiye (Yeni/Eski)' },
  BIL_AYAR: { key: 'BIL_AYAR', label: 'Bilezik & Ayar' },
  DOVIZ_PARITE: { key: 'DOVIZ_PARITE', label: 'Döviz & Parite' },
};

export const CATEGORY_LIST = [
  CATEGORY_META.ALL,
  CATEGORY_META.HAS_KURESEL,
  CATEGORY_META.SARRAFIYE,
  CATEGORY_META.BIL_AYAR,
  CATEGORY_META.DOVIZ_PARITE,
];

export function formatPrice(value, decimalPlaces = 2) {
  if (value === null || value === undefined || Number.isNaN(Number(value))) {
    return '-';
  }
  const decimals = Math.max(0, Math.min(4, Number(decimalPlaces ?? 2)));
  return new Intl.NumberFormat('tr-TR', {
    minimumFractionDigits: decimals,
    maximumFractionDigits: decimals,
  }).format(Number(value));
}

export function getCurrencyUnit(code) {
  if (!code) return '₺';
  const upper = code.toUpperCase();
  if (upper === 'ONS_ALTIN' || upper === 'ONS_GUMUS' || upper === 'PLATIN') return '$';
  if (upper === 'EUR_USD') return '';
  return '₺';
}

export function formatPercent(value) {
  if (value === null || value === undefined || Number.isNaN(Number(value))) {
    return '%0,00';
  }
  const num = Number(value);
  const sign = num > 0 ? '+' : '';
  const formatted = new Intl.NumberFormat('tr-TR', {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  }).format(num);
  return `${sign}%${formatted}`;
}

export function formatClock(isoString) {
  if (!isoString) return '--:--:--';
  const date = new Date(isoString);
  if (Number.isNaN(date.getTime())) return '--:--:--';
  return date.toLocaleTimeString('tr-TR', {
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
  });
}

export function formatChartTimestamp(isoString, range) {
  if (!isoString) return '';
  const date = new Date(isoString);
  if (Number.isNaN(date.getTime())) return '';

  if (range === '1h' || range === '24h') {
    return date.toLocaleTimeString('tr-TR', {
      hour: '2-digit',
      minute: '2-digit',
    });
  }
  return date.toLocaleDateString('tr-TR', {
    day: '2-digit',
    month: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
  });
}

export function formatFullDateTime(isoString) {
  if (!isoString) return '';
  const date = new Date(isoString);
  if (Number.isNaN(date.getTime())) return '';
  return date.toLocaleString('tr-TR', {
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  });
}

export function formatInvoiceDate(isoString) {
  if (!isoString) return '-';
  const date = new Date(isoString);
  if (Number.isNaN(date.getTime())) return '-';

  const datePart = date.toLocaleDateString('tr-TR', {
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
  });

  const hh = String(date.getHours()).padStart(2, '0');
  const mm = String(date.getMinutes()).padStart(2, '0');
  const timePart = `${hh}:${mm}`;

  // Bilsoft V4 tarihleri UTC 00:00Z döndüğünde TR (+03:00) 03:00 veya 00:00 görünür -> saati gizle
  if (timePart === '00:00' || timePart === '03:00') {
    return datePart;
  }

  return `${datePart} ${timePart}`;
}
