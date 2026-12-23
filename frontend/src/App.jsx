import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { AlertCircle, RefreshCw } from 'lucide-react';
import Navbar from './components/Navbar';
import BilsoftV5LoginGate from './components/BilsoftV5LoginGate';
import VitrinPage from './pages/VitrinPage';
import MarketTablePage from './pages/MarketTablePage';
import HistoryChartPage from './pages/HistoryChartPage';
import AdminPanelPage from './pages/AdminPanelPage';
import HasBalancePage from './pages/HasBalancePage';
import CounterPosPage from './pages/CounterPosPage';
import BilsoftV5HubPage from './pages/BilsoftV5HubPage';
import { api, setOnBilsoftV5Unauthorized } from './services/api';
import { createRatesHubConnection } from './services/signalr';

export default function App() {
  const [v5AuthChecking, setV5AuthChecking] = useState(true);
  const [v5AuthState, setV5AuthState] = useState(null);
  const [v5AuthNotice, setV5AuthNotice] = useState('');

  const [activeTab, setActiveTab] = useState('vitrin');
  const [isFullscreenVitrin, setIsFullscreenVitrin] = useState(false);
  const [selectedHistoryCode, setSelectedHistoryCode] = useState('HAS');

  const [ratesByCode, setRatesByCode] = useState({});
  const [flashMap, setFlashMap] = useState({});
  const [connectionState, setConnectionState] = useState('connecting');
  const [activeSourceName, setActiveSourceName] = useState('');
  const [isSimulationActive, setIsSimulationActive] = useState(false);
  const [lastUpdatedAt, setLastUpdatedAt] = useState(null);
  const [initialError, setInitialError] = useState('');

  const flashTimersRef = useRef({});
  const flashSeqRef = useRef(0);
  const ratesRef = useRef({});

  const triggerFlashes = useCallback((flashes) => {
    if (!flashes || flashes.length === 0) return;

    setFlashMap((prev) => {
      const next = { ...prev };
      for (const { code, dir } of flashes) {
        flashSeqRef.current += 1;
        next[code] = { dir, seq: flashSeqRef.current };
      }
      return next;
    });

    for (const { code } of flashes) {
      if (flashTimersRef.current[code]) {
        clearTimeout(flashTimersRef.current[code]);
      }
      flashTimersRef.current[code] = setTimeout(() => {
        setFlashMap((prev) => {
          if (!prev[code]) return prev;
          const next = { ...prev };
          delete next[code];
          return next;
        });
        delete flashTimersRef.current[code];
      }, 1050);
    }
  }, []);

  const applyEnvelope = useCallback(
    (envelope) => {
      if (!envelope) return;

      if (envelope.activeSourceName) {
        setActiveSourceName(envelope.activeSourceName);
      }
      if (typeof envelope.isSimulationActive === 'boolean') {
        setIsSimulationActive(envelope.isSimulationActive);
      }
      if (envelope.serverTimeUtc) {
        setLastUpdatedAt(envelope.serverTimeUtc);
      }

      const incoming = envelope.rates || [];
      if (incoming.length === 0) return;

      const prevMap = ratesRef.current;
      const flashesToTrigger = [];
      const nextMap = envelope.isFullSnapshot ? {} : { ...prevMap };

      for (const item of incoming) {
        const old = prevMap[item.code];
        nextMap[item.code] = item;

        if (!envelope.isFullSnapshot && old) {
          const oldMid = (Number(old.finalBuy) + Number(old.finalSell)) / 2;
          const newMid = (Number(item.finalBuy) + Number(item.finalSell)) / 2;
          if (newMid > oldMid) {
            flashesToTrigger.push({ code: item.code, dir: 'ARTIS' });
          } else if (newMid < oldMid) {
            flashesToTrigger.push({ code: item.code, dir: 'DUSUS' });
          } else if (item.direction === 'ARTIS' || item.direction === 'DUSUS') {
            flashesToTrigger.push({ code: item.code, dir: item.direction });
          }
        }
      }

      ratesRef.current = nextMap;
      setRatesByCode(nextMap);
      setInitialError('');

      if (flashesToTrigger.length > 0) {
        triggerFlashes(flashesToTrigger);
      }
    },
    [triggerFlashes]
  );

  const loadInitialRates = useCallback(async () => {
    try {
      const snapshot = await api.getLiveRates();
      applyEnvelope({ ...snapshot, isFullSnapshot: true });
    } catch (err) {
      setInitialError(
        err.message ||
          'Backend API sunucusuna bağlanılamadı (http://localhost:5050).'
      );
    }
  }, [applyEnvelope]);

  const isV5SessionActive = Boolean(
    v5AuthState &&
      (v5AuthState.requireRuntimeLogin === false ||
        v5AuthState.connected ||
        v5AuthState.isAuthenticated)
  );

  const checkV5Session = useCallback(async () => {
    setV5AuthChecking(true);
    try {
      const status = await api.bilsoftV5Status();
      setV5AuthState(status);
      setV5AuthNotice('');
    } catch (err) {
      setV5AuthState({ connected: false, isAuthenticated: false, requireRuntimeLogin: true });
      setV5AuthNotice(
        err.message || 'Backend API sunucusuna ulaşılamadı. Lütfen sunucunun çalıştığından emin olun.'
      );
    } finally {
      setV5AuthChecking(false);
    }
  }, []);

  useEffect(() => {
    checkV5Session();

    setOnBilsoftV5Unauthorized((msg) => {
      setV5AuthState((prev) => ({
        ...(prev || {}),
        connected: false,
        isAuthenticated: false,
        requireRuntimeLogin: true,
      }));
      setV5AuthNotice(msg || 'Oturum süresi doldu (401). Lütfen tekrar giriş yapın.');
    });

    return () => setOnBilsoftV5Unauthorized(null);
  }, [checkV5Session]);

  const handleV5LoginSuccess = useCallback(async (loginRes) => {
    setV5AuthNotice('');
    setV5AuthState((prev) => ({
      ...(prev || {}),
      connected: Boolean(loginRes?.connected ?? true),
      isAuthenticated: Boolean(loginRes?.connected ?? true),
      expiresAt: loginRes?.expiresAt || null,
      tokenExpiresAtUtc: loginRes?.expiresAt || null,
      selectedBranchId: loginRes?.selectedBranchId || null,
      selectedBranchName: loginRes?.selectedBranchName || null,
      statusMessage: loginRes?.message || 'Bilsoft V5 oturumu açıldı.',
      availableBranches: loginRes?.availableBranches || [],
      requireRuntimeLogin: true,
    }));

    try {
      const latestStatus = await api.bilsoftV5Status();
      setV5AuthState(latestStatus);
    } catch {
      // loginRes durumu zaten set edildi
    }
  }, []);

  const handleV5Logout = useCallback(async () => {
    try {
      await api.bilsoftV5Logout();
    } catch {
      // sunucu yanıt vermese de istemci tarafında giriş ekranına dön
    }
    setIsFullscreenVitrin(false);
    setV5AuthState((prev) => ({
      ...(prev || {}),
      connected: false,
      isAuthenticated: false,
      expiresAt: null,
      tokenExpiresAtUtc: null,
      selectedBranchId: null,
      selectedBranchName: null,
      statusMessage: 'Bilsoft V5 oturumu kapatıldı.',
      requireRuntimeLogin: true,
    }));
    setV5AuthNotice('');
  }, []);

  useEffect(() => {
    if (!isV5SessionActive) return undefined;

    loadInitialRates();

    let isDisposed = false;
    const connection = createRatesHubConnection();

    connection.on('ReceiveRateUpdates', (envelope) => {
      if (!isDisposed) {
        applyEnvelope(envelope);
      }
    });

    connection.onreconnecting(() => {
      if (!isDisposed) setConnectionState('reconnecting');
    });

    connection.onreconnected(async () => {
      if (isDisposed) return;
      setConnectionState('connected');
      try {
        const snapshot = await connection.invoke('GetSnapshot');
        applyEnvelope(snapshot);
      } catch {
        loadInitialRates();
      }
    });

    connection.onclose(() => {
      if (!isDisposed) setConnectionState('disconnected');
    });

    const startHub = async () => {
      setConnectionState('connecting');
      try {
        await connection.start();
        if (!isDisposed) setConnectionState('connected');
      } catch {
        if (!isDisposed) {
          setConnectionState('disconnected');
          setTimeout(() => {
            if (!isDisposed) startHub();
          }, 4000);
        }
      }
    };

    startHub();

    return () => {
      isDisposed = true;
      Object.values(flashTimersRef.current).forEach(clearTimeout);
      connection.stop().catch(() => {});
    };
  }, [isV5SessionActive, applyEnvelope, loadInitialRates]);

  const sortedRates = useMemo(
    () =>
      Object.values(ratesByCode).sort(
        (a, b) => (a.sortOrder ?? 0) - (b.sortOrder ?? 0)
      ),
    [ratesByCode]
  );

  const handleSelectForHistory = (code) => {
    setSelectedHistoryCode(code);
    setActiveTab('history');
  };

  if (v5AuthChecking) {
    return (
      <div className="min-h-screen bg-[#F3F3F4] text-[#010109] flex items-center justify-center p-4">
        <div className="bg-white border border-[#E4E4E7] rounded-2xl px-6 py-5 shadow-sm flex items-center gap-3 text-sm font-semibold text-[#494D5F]">
          <RefreshCw className="w-4 h-4 animate-spin text-[#023E8A]" />
          <span>Bilsoft V5 oturumu kontrol ediliyor...</span>
        </div>
      </div>
    );
  }

  if (!isV5SessionActive) {
    return (
      <BilsoftV5LoginGate
        initialMessage={v5AuthNotice}
        statusInfo={v5AuthState}
        onLoginSuccess={handleV5LoginSuccess}
      />
    );
  }

  if (isFullscreenVitrin) {
    return (
      <div className="min-h-screen bg-[#F3F3F4] text-[#010109] flex flex-col">
        <VitrinPage
          rates={sortedRates}
          flashMap={flashMap}
          isFullscreenVitrin={isFullscreenVitrin}
          onToggleFullscreenVitrin={setIsFullscreenVitrin}
          connectionState={connectionState}
          lastUpdatedAt={lastUpdatedAt}
        />
      </div>
    );
  }

  return (
    <Navbar
      activeTab={activeTab}
      onTabChange={(tab) => {
        setIsFullscreenVitrin(false);
        setActiveTab(tab);
      }}
      connectionState={connectionState}
      lastUpdatedAt={lastUpdatedAt}
      activeSourceName={activeSourceName}
      isSimulationActive={isSimulationActive}
      v5AuthState={v5AuthState}
      onLogout={handleV5Logout}
    >
      {initialError && sortedRates.length === 0 && (
        <div className="mb-6 bs-card border-[#E73A41]/30 p-5 flex flex-wrap items-center justify-between gap-4">
          <div className="flex items-start gap-3">
            <AlertCircle className="w-5 h-5 text-[#E73A41] mt-0.5 shrink-0" />
            <div>
              <h3 className="text-sm font-bold text-[#010109]">
                Sunucu Bağlantısı Bekleniyor
              </h3>
              <p className="text-xs text-[#616371] mt-0.5">{initialError}</p>
            </div>
          </div>
          <button
            type="button"
            onClick={loadInitialRates}
            className="inline-flex items-center gap-2 px-4 py-2 rounded-xl bg-[#023E8A] text-white text-xs font-bold hover:bg-[#023374] transition"
          >
            <RefreshCw className="w-3.5 h-3.5" />
            <span>Tekrar Dene</span>
          </button>
        </div>
      )}

      {activeTab === 'vitrin' && (
        <VitrinPage
          rates={sortedRates}
          flashMap={flashMap}
          isFullscreenVitrin={isFullscreenVitrin}
          onToggleFullscreenVitrin={setIsFullscreenVitrin}
          connectionState={connectionState}
          lastUpdatedAt={lastUpdatedAt}
        />
      )}

      {activeTab === 'market' && (
        <MarketTablePage
          rates={sortedRates}
          flashMap={flashMap}
          onSelectForHistory={handleSelectForHistory}
        />
      )}

      {activeTab === 'history' && (
        <HistoryChartPage
          rates={sortedRates}
          selectedCode={selectedHistoryCode}
          onSelectCode={setSelectedHistoryCode}
        />
      )}

      {activeTab === 'has-balance' && (
        <HasBalancePage
          rates={sortedRates}
          onNavigateToPos={() => setActiveTab('counter-pos')}
        />
      )}

      {activeTab === 'counter-pos' && (
        <CounterPosPage
          rates={sortedRates}
          onNavigateToAnalysis={() => setActiveTab('has-balance')}
        />
      )}

      {activeTab === 'bilsoft-v5' && (
        <BilsoftV5HubPage
          initialAuthState={v5AuthState}
          onAuthStateChange={setV5AuthState}
          onLogout={handleV5Logout}
        />
      )}

      {activeTab === 'admin' && <AdminPanelPage rates={sortedRates} />}
    </Navbar>
  );
}
