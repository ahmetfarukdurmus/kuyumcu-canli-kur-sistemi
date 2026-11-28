import React, { useEffect, useMemo, useState } from 'react';
import {
  Save,
  Server,
  ShieldAlert,
  CheckCircle2,
  RefreshCw,
  Radio,
  Power,
  Search,
  Sparkles,
  AlertTriangle,
} from 'lucide-react';
import { api } from '../services/api';
import {
  CATEGORY_LIST,
  CATEGORY_META,
  formatPrice,
  formatClock,
  getCurrencyUnit,
} from '../utils/formatters';

function previewCalculated(rawBuy, rawSell, draft, decimalPlaces) {
  const buyM = Number(draft.buyMargin) || 0;
  const sellM = Number(draft.sellMargin) || 0;
  const step = Number(draft.roundStep) || 0;

  let fb =
    draft.marginType === 'PERCENT'
      ? Number(rawBuy) * (1 - buyM / 100)
      : Number(rawBuy) - buyM;
  let fs =
    draft.marginType === 'PERCENT'
      ? Number(rawSell) * (1 + sellM / 100)
      : Number(rawSell) + sellM;

  if (step > 0) {
    fb = Math.round(fb / step) * step;
    fs = Math.round(fs / step) * step;
  }

  const factor = Math.pow(10, Math.max(0, Math.min(4, decimalPlaces ?? 2)));
  fb = Math.round(fb * factor) / factor;
  fs = Math.round(fs * factor) / factor;
  if (fs < fb) fs = fb;
  return { finalBuy: fb, finalSell: fs };
}

export default function AdminPanelPage({ rates }) {
  const [marginRows, setMarginRows] = useState([]);
  const [drafts, setDrafts] = useState({});
  const [dirtyIds, setDirtyIds] = useState(new Set());
  const [savingId, setSavingId] = useState(null);
  const [bulkSaving, setBulkSaving] = useState(false);

  const [sourceOverview, setSourceOverview] = useState(null);
  const [sourceActionBusy, setSourceActionBusy] = useState(false);

  const [selectedCategory, setSelectedCategory] = useState('ALL');
  const [search, setSearch] = useState('');
  const [toast, setToast] = useState(null);
  const [loading, setLoading] = useState(true);

  const liveRateMap = useMemo(() => {
    const map = {};
    for (const r of rates) {
      map[r.itemId] = r;
    }
    return map;
  }, [rates]);

  const showToast = (type, message) => {
    setToast({ type, message });
    setTimeout(() => {
      setToast((prev) => (prev?.message === message ? null : prev));
    }, 3500);
  };

  const loadAllAdminData = async (silent = false) => {
    if (!silent) setLoading(true);
    try {
      const [margins, sources] = await Promise.all([
        api.getAdminMargins(),
        api.getDataSources(),
      ]);
      setMarginRows(margins);
      setSourceOverview(sources);

      setDrafts((prev) => {
        const next = { ...prev };
        for (const row of margins) {
          if (!dirtyIds.has(row.itemId) || !next[row.itemId]) {
            next[row.itemId] = {
              marginType: row.marginType,
              buyMargin: row.buyMargin,
              sellMargin: row.sellMargin,
              roundStep: row.roundStep,
              isVitrin: row.isVitrin,
            };
          }
        }
        return next;
      });
    } catch (err) {
      showToast('error', err.message || 'Yönetim verileri yüklenemedi.');
    } finally {
      if (!silent) setLoading(false);
    }
  };

  useEffect(() => {
    loadAllAdminData(false);
    const interval = setInterval(async () => {
      try {
        const sources = await api.getDataSources();
        setSourceOverview(sources);
      } catch {
        // ignore background poll error
      }
    }, 3000);
    return () => clearInterval(interval);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const updateDraft = (itemId, patch) => {
    setDrafts((prev) => ({
      ...prev,
      [itemId]: {
        ...(prev[itemId] || {}),
        ...patch,
      },
    }));
    setDirtyIds((prev) => {
      const next = new Set(prev);
      next.add(itemId);
      return next;
    });
  };

  const handleSaveRow = async (itemId) => {
    const draft = drafts[itemId];
    if (!draft) return;

    setSavingId(itemId);
    try {
      await api.updateMargin(itemId, {
        marginType: draft.marginType,
        buyMargin: Number(draft.buyMargin),
        sellMargin: Number(draft.sellMargin),
        roundStep: Math.max(0.0001, Number(draft.roundStep) || 0.01),
        isVitrin: Boolean(draft.isVitrin),
      });

      setDirtyIds((prev) => {
        const next = new Set(prev);
        next.delete(itemId);
        return next;
      });

      await loadAllAdminData(true);
      showToast(
        'success',
        'Marj & vitrin ayarı kaydedildi ve anında tüm canlı ekranlara yayınlandı.'
      );
    } catch (err) {
      showToast('error', err.message || 'Kayıt sırasında hata oluştu.');
    } finally {
      setSavingId(null);
    }
  };

  const handleBulkSave = async () => {
    if (dirtyIds.size === 0) return;
    setBulkSaving(true);
    try {
      const payload = Array.from(dirtyIds).map((itemId) => {
        const d = drafts[itemId];
        return {
          itemId,
          marginType: d.marginType,
          buyMargin: Number(d.buyMargin),
          sellMargin: Number(d.sellMargin),
          roundStep: Math.max(0.0001, Number(d.roundStep) || 0.01),
          isVitrin: Boolean(d.isVitrin),
        };
      });

      await api.bulkUpdateMargins(payload);
      setDirtyIds(new Set());
      await loadAllAdminData(true);
      showToast(
        'success',
        `${payload.length} kalemin marj kuralı güncellendi ve anında SignalR ile yayınlandı.`
      );
    } catch (err) {
      showToast('error', err.message || 'Toplu kaydetme başarısız oldu.');
    } finally {
      setBulkSaving(false);
    }
  };

  const handleToggleSimulation = async () => {
    if (!sourceOverview) return;
    setSourceActionBusy(true);
    try {
      const updated = await api.toggleSimulation(!sourceOverview.forceSimulationMode);
      setSourceOverview(updated);
      showToast(
        'success',
        updated.forceSimulationMode
          ? 'Canlı Piyasa Simülasyon Modu manuel olarak aktifleştirildi.'
          : 'Canlı Piyasa Simülasyon Modu kapatıldı; harici kaynaklar önceliklendirildi.'
      );
    } catch (err) {
      showToast('error', err.message || 'Simülasyon modu değiştirilemedi.');
    } finally {
      setSourceActionBusy(false);
    }
  };

  const handleSwitchSource = async (sourceId) => {
    setSourceActionBusy(true);
    try {
      const updated = await api.switchDataSource(sourceId, true);
      setSourceOverview(updated);
      showToast(
        'success',
        sourceId === null
          ? 'Otomatik öncelik sırasına geçildi ve devre kesiciler sıfırlandı.'
          : 'Seçilen veri kaynağı öncelikli hale getirildi.'
      );
    } catch (err) {
      showToast('error', err.message || 'Veri kaynağı değiştirilemedi.');
    } finally {
      setSourceActionBusy(false);
    }
  };

  const handleToggleSourceActive = async (sourceId) => {
    setSourceActionBusy(true);
    try {
      const updated = await api.toggleDataSourceActive(sourceId);
      setSourceOverview(updated);
      showToast('success', 'Veri kaynağı aktiflik durumu güncellendi.');
    } catch (err) {
      showToast('error', err.message || 'Kaynak durumu güncellenemedi.');
    } finally {
      setSourceActionBusy(false);
    }
  };

  const filteredRows = useMemo(() => {
    const q = search.trim().toLocaleLowerCase('tr-TR');
    return marginRows.filter((row) => {
      if (selectedCategory !== 'ALL' && row.category !== selectedCategory) return false;
      if (!q) return true;
      return (
        row.name.toLocaleLowerCase('tr-TR').includes(q) ||
        row.code.toLocaleLowerCase('tr-TR').includes(q)
      );
    });
  }, [marginRows, selectedCategory, search]);

  return (
    <div className="space-y-6">
      {/* Başlık & Toast */}
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-extrabold tracking-tight text-[#0F172A]">
            Kuyumcu Marj ve Veri Kaynağı Yönetim Paneli
          </h1>
          <p className="text-sm text-[#475569] mt-0.5">
            Alış/satış marjlarını, yuvarlama adımlarını, vitrin kalemlerini ve canlı veri sağlayıcılarını yönetin.
          </p>
        </div>

        {toast && (
          <div
            className={`flex items-center gap-2 px-4 py-2.5 rounded-xl border text-sm font-semibold shadow-sm ${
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
      </div>

      {/* BÖLÜM 1: VERİ KAYNAĞI SAĞLIK DURUMU */}
      <section className="bg-white rounded-2xl border border-[#E2E8F0] shadow-sm p-5 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-4 pb-4 border-b border-[#E2E8F0]">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 rounded-xl bg-slate-50 border border-[#E2E8F0] flex items-center justify-center">
              <Server className="w-5 h-5 text-[#0F172A]" />
            </div>
            <div>
              <h2 className="text-base font-extrabold text-[#0F172A]">
                Veri Kaynağı Sağlık Durumu &amp; Devre Kesici (Circuit Breaker)
              </h2>
              <p className="text-xs text-[#475569]">
                Aktif Sağlayıcı:{' '}
                <span className="font-bold text-[#0F172A]">
                  {sourceOverview?.activeSourceName || '-'}
                </span>{' '}
                • Son Veri:{' '}
                <span className="font-semibold tabular-nums">
                  {formatClock(sourceOverview?.lastSuccessfulFetchUtc)}
                </span>
              </p>
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-2.5">
            {/* Manuel Canlı Simülasyon Modu Anahtarı */}
            <button
              type="button"
              disabled={sourceActionBusy || !sourceOverview}
              onClick={handleToggleSimulation}
              className={`inline-flex items-center gap-2 px-4 py-2 rounded-xl border text-xs font-bold transition ${
                sourceOverview?.forceSimulationMode
                  ? 'bg-amber-50 border-amber-300 text-amber-800 hover:bg-amber-100'
                  : 'bg-[#F8FAFC] border-[#E2E8F0] text-[#0F172A] hover:bg-slate-100'
              }`}
            >
              <Sparkles className="w-4 h-4" />
              <span>
                Canlı Simülasyon Modu:{' '}
                {sourceOverview?.forceSimulationMode ? 'AÇIK (Manuel)' : 'OTOMATİK YEDEK'}
              </span>
            </button>

            <button
              type="button"
              disabled={sourceActionBusy}
              onClick={() => handleSwitchSource(null)}
              className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl bg-white hover:bg-[#F8FAFC] border border-[#E2E8F0] text-xs font-semibold text-[#475569] hover:text-[#0F172A] transition"
            >
              <RefreshCw className={`w-3.5 h-3.5 ${sourceActionBusy ? 'animate-spin' : ''}`} />
              <span>Otomatik Önceliğe Dön &amp; Sıfırla</span>
            </button>
          </div>
        </div>

        <div className="grid grid-cols-1 md:grid-cols-2 xl:grid-cols-4 gap-4">
          {(sourceOverview?.sources || []).map((src) => {
            const isSim = src.endpointUrl.startsWith('internal://');
            return (
              <div
                key={src.id}
                className={`rounded-xl border p-4 flex flex-col justify-between gap-3 transition ${
                  src.isCurrentProvider
                    ? 'bg-green-50/40 border-green-300'
                    : src.isInCooldown
                    ? 'bg-red-50/40 border-red-200'
                    : 'bg-[#F8FAFC] border-[#E2E8F0]'
                }`}
              >
                <div className="space-y-2">
                  <div className="flex items-start justify-between gap-2">
                    <div>
                      <div className="flex items-center gap-2">
                        <span className="inline-flex items-center justify-center w-6 h-6 rounded-md bg-white border border-[#E2E8F0] text-xs font-extrabold text-[#0F172A]">
                          #{src.priority}
                        </span>
                        <h3 className="font-extrabold text-[#0F172A] text-sm">
                          {src.name}
                        </h3>
                      </div>
                      <p className="text-[11px] text-[#475569] mt-1 font-mono truncate max-w-[260px]">
                        {src.endpointUrl}
                      </p>
                    </div>

                    {src.isCurrentProvider ? (
                      <span className="inline-flex items-center gap-1 px-2.5 py-1 rounded-full bg-green-100 text-[#16A34A] text-[11px] font-bold">
                        <Radio className="w-3 h-3" />
                        AKTİF
                      </span>
                    ) : src.isInCooldown ? (
                      <span className="inline-flex items-center gap-1 px-2.5 py-1 rounded-full bg-red-100 text-[#DC2626] text-[11px] font-bold tabular-nums">
                        <ShieldAlert className="w-3 h-3" />
                        {src.cooldownRemainingSeconds} sn
                      </span>
                    ) : (
                      <span
                        className={`px-2.5 py-1 rounded-full text-[11px] font-bold ${
                          src.isActive
                            ? 'bg-white border border-[#E2E8F0] text-[#475569]'
                            : 'bg-slate-200 text-[#475569]'
                        }`}
                      >
                        {src.isActive ? 'HAZIR' : 'PASİF'}
                      </span>
                    )}
                  </div>

                  <div className="grid grid-cols-2 gap-2 text-xs pt-2 border-t border-[#E2E8F0]/80">
                    <div>
                      <span className="text-[#475569]">Hata Sayacı: </span>
                      <span
                        className={`font-bold tabular-nums ${
                          src.failCount > 0 ? 'text-[#DC2626]' : 'text-[#0F172A]'
                        }`}
                      >
                        {src.failCount} / 3
                      </span>
                    </div>
                    <div>
                      <span className="text-[#475569]">Zaman Aşımı: </span>
                      <span className="font-bold text-[#0F172A] tabular-nums">
                        {src.timeoutMs} ms
                      </span>
                    </div>
                  </div>

                  <div className="text-[11px] font-semibold text-[#475569] bg-white px-2.5 py-1.5 rounded-lg border border-[#E2E8F0]">
                    Son Durum: <span className="text-[#0F172A]">{src.lastStatus}</span>
                  </div>
                </div>

                <div className="flex items-center gap-2 pt-1">
                  <button
                    type="button"
                    disabled={sourceActionBusy || src.isCurrentProvider}
                    onClick={() => handleSwitchSource(src.id)}
                    className={`flex-1 py-1.5 px-3 rounded-lg text-xs font-bold border transition ${
                      src.isCurrentProvider
                        ? 'bg-green-50 border-green-200 text-[#16A34A] cursor-default'
                        : 'bg-white hover:bg-[#0F172A] hover:text-white border-[#E2E8F0] text-[#0F172A]'
                    }`}
                  >
                    {src.isCurrentProvider
                      ? 'Şu An Kullanılıyor'
                      : isSim
                      ? 'Simülasyona Geç'
                      : 'Aktif Kaynak Yap'}
                  </button>

                  {!isSim && (
                    <button
                      type="button"
                      disabled={sourceActionBusy}
                      onClick={() => handleToggleSourceActive(src.id)}
                      className={`p-1.5 rounded-lg border transition ${
                        src.isActive
                          ? 'bg-white border-[#E2E8F0] text-[#475569] hover:text-[#DC2626] hover:border-red-200'
                          : 'bg-red-50 border-red-200 text-[#DC2626] hover:bg-green-50 hover:text-[#16A34A]'
                      }`}
                      title={src.isActive ? 'Kaynağı Pasife Al' : 'Kaynağı Aktifleştir'}
                    >
                      <Power className="w-4 h-4" />
                    </button>
                  )}
                </div>
              </div>
            );
          })}
        </div>
      </section>

      {/* BÖLÜM 2: KUYUMCU MARJ YÖNETİMİ TABLOSU */}
      <section className="bg-white rounded-2xl border border-[#E2E8F0] shadow-sm overflow-hidden">
        <div className="p-5 border-b border-[#E2E8F0] flex flex-wrap items-center justify-between gap-4">
          <div>
            <h2 className="text-base font-extrabold text-[#0F172A]">
              Kuyumcu Marj, Yuvarlama ve Vitrin Yönetimi
            </h2>
            <p className="text-xs text-[#475569] mt-0.5">
              Kaydettiğiniz anda sunucu önbelleği yenilenir ve 3 saniyeyi beklemeden tüm ekranlara SignalR ile yayınlanır.
            </p>
          </div>

          <div className="flex flex-wrap items-center gap-3">
            <div className="relative">
              <Search className="w-4 h-4 text-[#475569] absolute left-3 top-1/2 -translate-y-1/2" />
              <input
                type="text"
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                placeholder="Kalem ara..."
                className="pl-9 pr-3 py-2 bg-[#F8FAFC] border border-[#E2E8F0] rounded-xl text-xs text-[#0F172A] focus:outline-none focus:ring-2 focus:ring-amber-500/30 focus:border-amber-500 w-52"
              />
            </div>

            {dirtyIds.size > 0 && (
              <button
                type="button"
                disabled={bulkSaving}
                onClick={handleBulkSave}
                className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-[#16A34A] hover:bg-green-700 text-white text-xs font-bold shadow-sm transition"
              >
                <Save className="w-4 h-4" />
                <span>
                  {bulkSaving
                    ? 'Kaydediliyor...'
                    : `Değişiklikleri Toplu Kaydet (${dirtyIds.size})`}
                </span>
              </button>
            )}
          </div>
        </div>

        {/* Kategori Sekmeleri */}
        <div className="px-5 py-3 bg-[#F8FAFC] border-b border-[#E2E8F0] flex items-center gap-2 overflow-x-auto">
          {CATEGORY_LIST.map((cat) => {
            const active = selectedCategory === cat.key;
            return (
              <button
                key={cat.key}
                type="button"
                onClick={() => setSelectedCategory(cat.key)}
                className={`px-3 py-1.5 rounded-lg text-xs font-semibold whitespace-nowrap border transition ${
                  active
                    ? 'bg-[#0F172A] text-white border-[#0F172A]'
                    : 'bg-white text-[#475569] border-[#E2E8F0] hover:text-[#0F172A]'
                }`}
              >
                {cat.label}
              </button>
            );
          })}
        </div>

        {/* Marj Düzenleme Tablosu */}
        <div className="overflow-x-auto">
          <table className="w-full text-left border-collapse">
            <thead>
              <tr className="bg-[#F8FAFC] border-b border-[#E2E8F0] text-[11px] font-bold uppercase tracking-wider text-[#475569]">
                <th className="py-3 px-4">Kalem</th>
                <th className="py-3 px-3">Marj Tipi</th>
                <th className="py-3 px-3">Alış Marjı</th>
                <th className="py-3 px-3">Satış Marjı</th>
                <th className="py-3 px-3">Yuvarlama Adımı</th>
                <th className="py-3 px-3 text-right">Önizleme (Alış / Satış)</th>
                <th className="py-3 px-3 text-center">Vitrinde Göster</th>
                <th className="py-3 px-4 text-right">İşlem</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-[#E2E8F0] text-sm">
              {loading ? (
                <tr>
                  <td colSpan={8} className="py-12 text-center text-[#475569]">
                    Marj kuralları yükleniyor...
                  </td>
                </tr>
              ) : (
                filteredRows.map((row) => {
                  const draft = drafts[row.itemId] || {
                    marginType: row.marginType,
                    buyMargin: row.buyMargin,
                    sellMargin: row.sellMargin,
                    roundStep: row.roundStep,
                    isVitrin: row.isVitrin,
                  };
                  const isDirty = dirtyIds.has(row.itemId);
                  const live = liveRateMap[row.itemId];
                  const rawBuy = live?.rawBuy ?? row.rawBuy;
                  const rawSell = live?.rawSell ?? row.rawSell;
                  const preview = previewCalculated(
                    rawBuy,
                    rawSell,
                    draft,
                    row.decimalPlaces
                  );
                  const unit = getCurrencyUnit(row.code);

                  return (
                    <tr
                      key={row.itemId}
                      className={`hover:bg-[#F8FAFC]/80 transition-colors ${
                        isDirty ? 'bg-amber-50/40' : ''
                      }`}
                    >
                      <td className="py-3 px-4">
                        <div className="font-bold text-[#0F172A]">{row.name}</div>
                        <div className="text-[11px] text-[#475569] flex items-center gap-1.5">
                          <span className="font-mono">{row.code}</span>
                          <span>•</span>
                          <span>{CATEGORY_META[row.category]?.label || row.category}</span>
                        </div>
                      </td>

                      <td className="py-3 px-3">
                        <select
                          value={draft.marginType}
                          onChange={(e) =>
                            updateDraft(row.itemId, { marginType: e.target.value })
                          }
                          className="px-2.5 py-1.5 bg-white border border-[#E2E8F0] rounded-lg text-xs font-semibold text-[#0F172A] focus:outline-none focus:border-amber-500"
                        >
                          <option value="FIXED">Sabit TL</option>
                          <option value="PERCENT">Yüzde %</option>
                        </select>
                      </td>

                      <td className="py-3 px-3">
                        <input
                          type="number"
                          step="0.01"
                          value={draft.buyMargin}
                          onChange={(e) =>
                            updateDraft(row.itemId, { buyMargin: e.target.value })
                          }
                          className="w-24 px-2.5 py-1.5 bg-white border border-[#E2E8F0] rounded-lg text-xs font-semibold text-[#0F172A] tabular-nums focus:outline-none focus:border-amber-500"
                        />
                      </td>

                      <td className="py-3 px-3">
                        <input
                          type="number"
                          step="0.01"
                          value={draft.sellMargin}
                          onChange={(e) =>
                            updateDraft(row.itemId, { sellMargin: e.target.value })
                          }
                          className="w-24 px-2.5 py-1.5 bg-white border border-[#E2E8F0] rounded-lg text-xs font-semibold text-[#0F172A] tabular-nums focus:outline-none focus:border-amber-500"
                        />
                      </td>

                      <td className="py-3 px-3">
                        <input
                          type="number"
                          step="0.01"
                          min="0.0001"
                          value={draft.roundStep}
                          onChange={(e) =>
                            updateDraft(row.itemId, { roundStep: e.target.value })
                          }
                          className="w-24 px-2.5 py-1.5 bg-white border border-[#E2E8F0] rounded-lg text-xs font-semibold text-[#0F172A] tabular-nums focus:outline-none focus:border-amber-500"
                        />
                      </td>

                      <td className="py-3 px-3 text-right tabular-nums">
                        <div className="text-xs font-bold text-[#0F172A]">
                          {formatPrice(preview.finalBuy, row.decimalPlaces)} /{' '}
                          <span className="text-[#16A34A]">
                            {formatPrice(preview.finalSell, row.decimalPlaces)}
                          </span>{' '}
                          <span className="text-[#475569]">{unit}</span>
                        </div>
                        <div className="text-[11px] text-[#475569]">
                          Ham: {formatPrice(rawBuy, row.decimalPlaces)} /{' '}
                          {formatPrice(rawSell, row.decimalPlaces)}
                        </div>
                      </td>

                      <td className="py-3 px-3 text-center">
                        <button
                          type="button"
                          role="switch"
                          aria-checked={Boolean(draft.isVitrin)}
                          onClick={() =>
                            updateDraft(row.itemId, { isVitrin: !draft.isVitrin })
                          }
                          className={`relative inline-flex h-6 w-11 items-center rounded-full transition-colors ${
                            draft.isVitrin ? 'bg-[#16A34A]' : 'bg-slate-300'
                          }`}
                        >
                          <span
                            className={`inline-block h-4 w-4 transform rounded-full bg-white shadow transition-transform ${
                              draft.isVitrin ? 'translate-x-6' : 'translate-x-1'
                            }`}
                          />
                        </button>
                      </td>

                      <td className="py-3 px-4 text-right">
                        <button
                          type="button"
                          disabled={savingId === row.itemId}
                          onClick={() => handleSaveRow(row.itemId)}
                          className={`inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg text-xs font-bold transition ${
                            isDirty
                              ? 'bg-[#0F172A] hover:bg-slate-800 text-white shadow-sm'
                              : 'bg-[#F8FAFC] hover:bg-slate-100 text-[#475569] border border-[#E2E8F0]'
                          }`}
                        >
                          <Save className="w-3.5 h-3.5" />
                          <span>
                            {savingId === row.itemId ? 'Kaydediliyor' : 'Kaydet'}
                          </span>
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
  );
}
