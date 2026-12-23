import React, { useState } from 'react';
import {
  LogIn,
  ShieldCheck,
  AlertCircle,
  Tv,
  Package,
  Scale,
  ArrowRight,
} from 'lucide-react';
import { api } from '../services/api';

const LOGIN_HIGHLIGHTS = [
  {
    icon: Tv,
    title: 'Canlı Kur & TV Vitrin Panosu',
    desc: '3 saniyede bir güncellenen piyasa kurları, anlık makas takibi ve tam ekran mağaza vitrini.',
  },
  {
    icon: Package,
    title: 'Bilsoft V5 Stok, Barkod & Fatura',
    desc: 'Canlı stok-varyant yönetimi, barkodlu satış ve tek tıkla Bilsoft V5 satış/bozum faturası.',
  },
  {
    icon: Scale,
    title: 'Has Altın Kâr/Zarar & 60 sn POS',
    desc: 'Pazarlık anında 60 saniye kur kilidi ve gram bazlı gerçek altın sermaye analizi.',
  },
];

export default function BilsoftV5LoginGate({
  initialMessage = '',
  statusInfo = null,
  onLoginSuccess,
}) {
  const [taxNo, setTaxNo] = useState('');
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [branchId, setBranchId] = useState('');
  const [submitting, setSubmitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState(initialMessage);

  const handleSubmit = async (e) => {
    e.preventDefault();
    if (!username.trim() || !password) {
      setErrorMsg('Kullanıcı adı ve parola zorunludur.');
      return;
    }

    setSubmitting(true);
    setErrorMsg('');
    try {
      const loginRes = await api.bilsoftV5Login({
        taxNo: taxNo.trim() || null,
        username: username.trim(),
        password,
        branchId: branchId.trim() || null,
      });

      setPassword('');
      onLoginSuccess?.(loginRes);
    } catch (err) {
      setErrorMsg(err.message || 'Bilsoft V5 girişi başarısız oldu.');
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="min-h-screen bg-[#F3F3F4] text-[#010109] flex items-center justify-center p-4 sm:p-6">
      <div className="w-full max-w-4xl bs-card overflow-hidden grid grid-cols-1 lg:grid-cols-12">
        {/* Sol Kurumsal Bilgi Paneli (Bilsoft 2025 Gradient) */}
        <div className="lg:col-span-5 bg-bilsoft-gradient p-7 sm:p-9 text-white flex flex-col justify-between gap-8 relative overflow-hidden">
          <div className="space-y-6 relative z-10">
            {/* Beyaz Kapsülde Orijinal Bilsoft Logosu */}
            <div className="inline-flex items-center bg-white rounded-xl px-4 py-2.5 shadow-sm">
              <img
                src="/bilsoft-logo.svg"
                alt="Bilsoft"
                className="h-7 w-auto max-w-[190px] object-contain select-none"
              />
            </div>

            <div>
              <div className="inline-flex items-center gap-1.5 text-[11px] font-bold uppercase tracking-[0.12em] text-[#FFD583] mb-2">
                <span className="w-1.5 h-1.5 rounded-full bg-[#F48220]" />
                <span>Kuyumcu Finans &amp; ERP</span>
              </div>
              <h1 className="text-2xl font-extrabold tracking-tight leading-snug text-white">
                Canlı Kur, Tezgah POS ve Bilsoft V5 Tek Ekranda
              </h1>
            </div>

            <div className="space-y-4 pt-1">
              {LOGIN_HIGHLIGHTS.map((item) => {
                const Icon = item.icon;
                return (
                  <div key={item.title} className="flex items-start gap-3">
                    <div className="w-9 h-9 rounded-xl bg-white/12 border border-white/20 flex items-center justify-center shrink-0 mt-0.5">
                      <Icon className="w-4 h-4 text-[#FFD583]" />
                    </div>
                    <div>
                      <div className="text-sm font-bold text-white leading-tight">
                        {item.title}
                      </div>
                      <p className="text-xs text-[#E5F0FF]/85 mt-0.5 leading-relaxed">
                        {item.desc}
                      </p>
                    </div>
                  </div>
                );
              })}
            </div>
          </div>

          <div className="pt-5 border-t border-white/15 flex items-center justify-between text-[11px] text-[#E5F0FF]/85 relative z-10">
            <span className="font-semibold">Bilsoft V5 Kurumsal Oturum</span>
            {statusInfo?.baseUrl && (
              <span className="font-mono font-bold px-2 py-0.5 rounded-md bg-white/15 border border-white/20 text-white">
                API V5
              </span>
            )}
          </div>
        </div>

        {/* Sağ Temiz Beyaz Giriş Formu */}
        <div className="lg:col-span-7 bg-white p-7 sm:p-10 flex flex-col justify-center">
          <div className="mb-6">
            <h2 className="text-xl font-extrabold tracking-tight text-[#010109]">
              Bilsoft V5 Firma Girişi
            </h2>
            <p className="text-xs sm:text-sm text-[#616371] mt-1">
              Devam etmek için Bilsoft V5 kullanıcı bilgilerinizle güvenli oturum açın.
            </p>
          </div>

          {(errorMsg || initialMessage) && (
            <div className="mb-5 bg-[#F8D9DF] border border-[#E73A41]/30 rounded-xl px-4 py-3 flex items-start gap-2.5 text-xs font-semibold text-[#B91228]">
              <AlertCircle className="w-4 h-4 shrink-0 mt-0.5" />
              <span>{errorMsg || initialMessage}</span>
            </div>
          )}

          <form onSubmit={handleSubmit} className="space-y-4">
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
              <div>
                <label className="block text-xs font-bold text-[#494D5F] mb-1.5">
                  Vergi No / TCKN
                </label>
                <input
                  type="text"
                  autoComplete="off"
                  value={taxNo}
                  onChange={(e) => setTaxNo(e.target.value)}
                  placeholder="Firma vergi numarası"
                  className="w-full px-3.5 py-2.5 bg-[#F3F3F4]/70 border border-[#E4E4E7] rounded-xl text-sm font-semibold text-[#010109] placeholder-[#808392] focus:outline-none focus:bg-white focus:border-[#023E8A] focus:ring-2 focus:ring-[#023E8A]/15 transition"
                />
              </div>

              <div>
                <label className="block text-xs font-bold text-[#494D5F] mb-1.5">
                  Şube ID (Opsiyonel)
                </label>
                <input
                  type="text"
                  autoComplete="off"
                  value={branchId}
                  onChange={(e) => setBranchId(e.target.value)}
                  placeholder="Boşsa ilk şube seçilir"
                  className="w-full px-3.5 py-2.5 bg-[#F3F3F4]/70 border border-[#E4E4E7] rounded-xl text-sm font-semibold text-[#010109] placeholder-[#808392] focus:outline-none focus:bg-white focus:border-[#023E8A] focus:ring-2 focus:ring-[#023E8A]/15 transition"
                />
              </div>
            </div>

            <div>
              <label className="block text-xs font-bold text-[#494D5F] mb-1.5">
                Kullanıcı Adı / E-Posta *
              </label>
              <input
                type="text"
                required
                autoComplete="username"
                value={username}
                onChange={(e) => setUsername(e.target.value)}
                placeholder="Kullanıcı adı veya e-posta"
                className="w-full px-3.5 py-2.5 bg-[#F3F3F4]/70 border border-[#E4E4E7] rounded-xl text-sm font-semibold text-[#010109] placeholder-[#808392] focus:outline-none focus:bg-white focus:border-[#023E8A] focus:ring-2 focus:ring-[#023E8A]/15 transition"
              />
            </div>

            <div>
              <label className="block text-xs font-bold text-[#494D5F] mb-1.5">
                Parola *
              </label>
              <input
                type="password"
                required
                autoComplete="current-password"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                placeholder="••••••••"
                className="w-full px-3.5 py-2.5 bg-[#F3F3F4]/70 border border-[#E4E4E7] rounded-xl text-sm font-semibold text-[#010109] placeholder-[#808392] focus:outline-none focus:bg-white focus:border-[#023E8A] focus:ring-2 focus:ring-[#023E8A]/15 transition"
              />
            </div>

            <button
              type="submit"
              disabled={submitting}
              className="w-full mt-2 py-3.5 px-5 rounded-xl bg-[#F48220] hover:bg-[#E16F0B] text-white text-sm font-extrabold flex items-center justify-center gap-2 shadow-[0_6px_18px_rgba(244,130,32,0.28)] transition disabled:opacity-50"
            >
              <LogIn className="w-4 h-4" />
              <span>{submitting ? 'Oturum Açılıyor...' : 'Bilsoft V5 ile Giriş Yap'}</span>
              {!submitting && <ArrowRight className="w-4 h-4" />}
            </button>
          </form>

          <div className="mt-6 pt-4 border-t border-[#E4E4E7] flex items-center gap-2 text-[11px] text-[#616371]">
            <ShieldCheck className="w-4 h-4 text-[#1EA853] shrink-0" />
            <span>
              Kimlik bilgileri diske yazılmaz; yalnızca bellek içi oturum süresince saklanır.
            </span>
          </div>
        </div>
      </div>
    </div>
  );
}
