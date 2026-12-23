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
          <h1 className="text-2xl font-extrabold tracking-tight text-[#010109]">
            Kuyumcu Marj ve Veri Kaynağı Yönetim Paneli
          </h1>
          <p className="text-sm text-[#616371] mt-0.5">
            Alış/satış marjlarını, yuvarlama adımlarını, vitrin kalemlerini ve canlı veri sağlayıcılarını yönetin.
          </p>
        </div>

        {toast && (
          <div
            className={`flex items-center gap-2 px-4 py-2.5 rounded-xl border text-sm font-semibold shadow-sm ${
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
      </div>

      {/* BÖLÜM 1: VERİ KAYNAĞI SAĞLIK DURUMU */}
      <section className="bs-card p-5 space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-4 pb-4 border-b border-[#E4E4E7]">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 rounded-xl bg-[#E5F0FF] border border-[#B0D2FE] flex items-center justify-center">
              <Server className="w-5 h-5 text-[#023E8A]" />
            </div>
            <div>
              <h2 className="text-base font-extrabold text-[#010109]">
                Veri Kaynağı Sağlık Durumu &amp; Devre Kesici (Circuit Breaker)
              </h2>
              <p className="text-xs text-[#616371]">
                Aktif Sağlayıcı:{' '}
                <span className="font-bold text-[#023E8A]">
                  {sourceOverview?.activeSourceName || '-'}
                </span>{' '}
                • Son Veri:{' '}
                <span className="font-semibold tabular-nums text-[#28283A]">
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
                  ? 'bg-[#FFEFC7] border-[#F48220]/50 text-[#A95308] hover:bg-[#FEE2AB]'
                  : 'bg-[#F3F3F4] border-[#E4E4E7] text-[#28283A] hover:bg-[#E5F0FF] hover:text-[#023E8A] hover:border-[#B0D2FE]'
              }`}
            >
              <Sparkles className="w-4 h-4 text-[#F48220]" />
              <span>
                Canlı Simülasyon Modu:{' '}
                {sourceOverview?.forceSimulationMode ? 'AÇIK (Manuel)' : 'OTOMATİK YEDEK'}
              </span>
            </button>

            <button
              type="button"
              disabled={sourceActionBusy}
              onClick={() => handleSwitchSource(null)}
              className="inline-flex items-center gap-1.5 px-3.5 py-2 rounded-xl bg-white hover:bg-[#E5F0FF]/50 border border-[#E4E4E7] hover:border-[#B0D2FE] text-xs font-semibold text-[#494D5F] hover:text-[#023E8A] transition"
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
                    ? 'bg-[#ECFCF2]/60 border-[#1EA853]/40'
                    : src.isInCooldown
                    ? 'bg-[#F8D9DF]/50 border-[#E73A41]/30'
                    : 'bg-[#F3F3F4]/70 border-[#E4E4E7]'
                }`}
              >
                <div className="space-y-2">
                  <div className="flex items-start justify-between gap-2">
                    <div>
                      <div className="flex items-center gap-2">
                        <span className="inline-flex items-center justify-center w-6 h-6 rounded-md bg-white border border-[#E4E4E7] text-xs font-extrabold text-[#023E8A]">
                          #{src.priority}
                        </span>
                        <h3 className="font-extrabold text-[#010109] text-sm">
                          {src.name}
                        </h3>
                      </div>
                      <p className="text-[11px] text-[#616371] mt-1 font-mono truncate max-w-[260px]">
                        {src.endpointUrl}
                      </p>
                    </div>

                    {src.isCurrentProvider ? (
                      <span className="inline-flex items-center gap-1 px-2.5 py-1 rounded-full bg-[#ECFCF2] border border-[#1EA853]/30 text-[#178541] text-[11px] font-bold">
                        <Radio className="w-3 h-3" />
                        AKTİF
                      </span>
                    ) : src.isInCooldown ? (
                      <span className="inline-flex items-center gap-1 px-2.5 py-1 rounded-full bg-[#F8D9DF] text-[#B91228] text-[11px] font-bold tabular-nums">
                        <ShieldAlert className="w-3 h-3" />
                        {src.cooldownRemainingSeconds} sn
                      </span>
                    ) : (
                      <span
                        className={`px-2.5 py-1 rounded-full text-[11px] font-bold ${
                          src.isActive
                            ? 'bg-white border border-[#E4E4E7] text-[#494D5F]'
                            : 'bg-[#E4E4E7] text-[#616371]'
                        }`}
                      >
                        {src.isActive ? 'HAZIR' : 'PASİF'}
                      </span>
                    )}
                  </div>

                  <div className="grid grid-cols-2 gap-2 text-xs pt-2 border-t border-[#E4E4E7]">
                    <div>
                      <span className="text-[#616371]">Hata Sayacı: </span>
                      <span
                        className={`font-bold tabular-nums ${
                          src.failCount > 0 ? 'text-[#B91228]' : 'text-[#010109]'
                        }`}
                      >
                        {src.failCount} / 3
                      </span>
                    </div>
                    <div>
                      <span className="text-[#616371]">Zaman Aşımı: </span>
                      <span className="font-bold text-[#010109] tabular-nums">
                        {src.timeoutMs} ms
                      </span>
                    </div>
                  </div>

                  <div className="text-[11px] font-semibold text-[#616371] bg-white px-2.5 py-1.5 rounded-lg border border-[#E4E4E7]">
                    Son Durum: <span className="text-[#010109]">{src.lastStatus}</span>
                  </div>
                </div>

                <div className="flex items-center gap-2 pt-1">
                  <button
                    type="button"
                    disabled={sourceActionBusy || src.isCurrentProvider}
                    onClick={() => handleSwitchSource(src.id)}
                    className={`flex-1 py-1.5 px-3 rounded-lg text-xs font-bold border transition ${
                      src.isCurrentProvider
                        ? 'bg-[#ECFCF2] border-[#1EA853]/30 text-[#178541] cursor-default'
                        : 'bg-white hover:bg-[#023E8A] hover:text-white hover:border-[#023E8A] border-[#E4E4E7] text-[#023E8A]'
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
                          ? 'bg-white border-[#E4E4E7] text-[#616371] hover:text-[#B91228] hover:border-[#E73A41]/40'
                          : 'bg-[#F8D9DF] border-[#E73A41]/30 text-[#B91228] hover:bg-[#ECFCF2] hover:text-[#178541]'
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
      <section className="bs-card overflow-hidden">
        <div className="p-5 border-b border-[#E4E4E7] flex flex-wrap items-center justify-between gap-4">
          <div>
            <h2 className="text-base font-extrabold text-[#010109]">
              Kuyumcu Marj, Yuvarlama ve Vitrin Yönetimi
            </h2>
            <p className="text-xs text-[#616371] mt-0.5">
              Kaydettiğiniz anda sunucu önbelleği yenilenir ve 3 saniyeyi beklemeden tüm ekranlara SignalR ile yayınlanır.
            </p>
          </div>

          <div className="flex flex-wrap items-center gap-3">
            <div className="relative">
              <Search className="w-4 h-4 text-[#616371] absolute left-3 top-1/2 -translate-y-1/2" />
              <input
                type="text"
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                placeholder="Kalem ara..."
                className="pl-9 pr-3 py-2 bg-[#F3F3F4] border border-[#E4E4E7] rounded-xl text-xs text-[#010109] placeholder-[#808392] focus:outline-none focus:bg-white focus:ring-2 focus:ring-[#023E8A]/20 focus:border-[#023E8A] w-52"
              />
            </div>

            {dirtyIds.size > 0 && (
              <button
                type="button"
                disabled={bulkSaving}
                onClick={handleBulkSave}
                className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-[#F48220] hover:bg-[#E16F0B] text-white text-xs font-bold shadow-sm transition"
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
        <div className="px-5 py-3 bg-[#F3F3F4] border-b border-[#E4E4E7] flex items-center gap-2 overflow-x-auto">
          {CATEGORY_LIST.map((cat) => {
            const active = selectedCategory === cat.key;
            return (
              <button
                key={cat.key}
                type="button"
                onClick={() => setSelectedCategory(cat.key)}
                className={`px-3 py-1.5 rounded-lg text-xs font-semibold whitespace-nowrap border transition ${
                  active
                    ? 'bg-[#023E8A] text-white border-[#023E8A]'
                    : 'bg-white text-[#494D5F] border-[#E4E4E7] hover:text-[#023E8A] hover:border-[#7CB4FD]'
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
              <tr className="bg-[#E5F0FF]/45 border-b border-[#E4E4E7] text-[11px] font-bold uppercase tracking-wider text-[#023E8A]">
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
            <tbody className="divide-y divide-[#E4E4E7] text-sm">
              {loading ? (
                <tr>
                  <td colSpan={8} className="py-12 text-center text-[#616371]">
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
                      className={`even:bg-[#F3F3F4]/35 hover:bg-[#E5F0FF]/30 transition-colors ${
                        isDirty ? '!bg-[#FFF4D8]/65' : ''
                      }`}
                    >
                      <td className="py-3 px-4">
                        <div className="font-bold text-[#010109]">{row.name}</div>
                        <div className="text-[11px] text-[#616371] flex items-center gap-1.5">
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
                          className="px-2.5 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109] focus:outline-none focus:border-[#023E8A]"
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
                          className="w-24 px-2.5 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109] tabular-nums focus:outline-none focus:border-[#023E8A]"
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
                          className="w-24 px-2.5 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109] tabular-nums focus:outline-none focus:border-[#023E8A]"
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
                          className="w-24 px-2.5 py-1.5 bg-white border border-[#E4E4E7] rounded-lg text-xs font-semibold text-[#010109] tabular-nums focus:outline-none focus:border-[#023E8A]"
                        />
                      </td>

                      <td className="py-3 px-3 text-right tabular-nums">
                        <div className="text-xs font-bold text-[#010109]">
                          {formatPrice(preview.finalBuy, row.decimalPlaces)} /{' '}
                          <span className="text-[#178541]">
                            {formatPrice(preview.finalSell, row.decimalPlaces)}
                          </span>{' '}
                          <span className="text-[#616371]">{unit}</span>
                        </div>
                        <div className="text-[11px] text-[#616371]">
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
                            draft.isVitrin ? 'bg-[#1EA853]' : 'bg-[#A6AAB4]'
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
                              ? 'bg-[#F48220] hover:bg-[#E16F0B] text-white shadow-sm'
                              : 'bg-[#F3F3F4] hover:bg-[#E5F0FF] text-[#494D5F] hover:text-[#023E8A] border border-[#E4E4E7]'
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
