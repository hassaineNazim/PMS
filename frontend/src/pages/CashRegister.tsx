import { useEffect, useState } from 'react';
import { api, apiError } from '../api/client';
import type { CashSessionDto } from '../api/types';
import { PageHeader, Badge, money } from '../components/ui';
import { t, locale } from '../i18n';

export default function CashRegister() {
  const [current, setCurrent] = useState<CashSessionDto | null>(null);
  const [history, setHistory] = useState<CashSessionDto[]>([]);
  const [openingFloat, setOpeningFloat] = useState(0);
  const [counted, setCounted] = useState(0);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  function load() {
    api.get<CashSessionDto | ''>('/cash/current').then((r) => setCurrent(r.data || null)).catch((e) => setError(apiError(e)));
    api.get<CashSessionDto[]>('/cash/history').then((r) => setHistory(r.data)).catch(() => {});
  }
  useEffect(load, []);

  async function open() {
    if (openingFloat < 0) { alert(t("Le fond d'ouverture ne peut pas être négatif.")); return; }
    setBusy(true);
    try { await api.post('/cash/open', { openingFloat }); load(); } catch (e) { alert(apiError(e)); } finally { setBusy(false); }
  }
  async function close() {
    if (counted < 0) { alert(t('Le montant compté ne peut pas être négatif.')); return; }
    setBusy(true);
    try {
      const res = await api.post<CashSessionDto>('/cash/close', { countedCash: counted });
      alert(`Caisse clôturée. Écart : ${money(res.data.discrepancy ?? 0)}`);
      load();
    } catch (e) { alert(apiError(e)); } finally { setBusy(false); }
  }

  return (
    <>
      <PageHeader title={t("Caisse")} />
      <div className="content">
        {error && <div className="error">{error}</div>}
        <div className="card" style={{ marginBottom: 16 }}>
          {current ? (
            <>
              <h3>{t("Session ouverte")}</h3>
              <div className="grid cols-4">
                <Kpi label={t("Fond d'ouverture")} value={money(current.openingFloat)} />
                <Kpi label={t("Mouvements espèces")} value={money(current.cashMovements)} />
                <Kpi label={t("Espèces attendues")} value={money(current.expectedCash)} />
                <Kpi label={t("Ouverte le")} value={new Date(current.openedAt).toLocaleString(locale())} />
              </div>
              <div className="row" style={{ marginTop: 14, alignItems: 'flex-end' }}>
                <div><label>{t("Montant compté en caisse")}</label><input type="number" min={0} value={counted} onChange={(e) => setCounted(+e.target.value)} /></div>
                <button className="btn danger" disabled={busy} onClick={close}>{t("Clôturer la caisse")}</button>
              </div>
            </>
          ) : (
            <>
              <h3>{t("Aucune caisse ouverte")}</h3>
              <div className="row" style={{ alignItems: 'flex-end' }}>
                <div><label>{t("Fond de caisse initial")}</label><input type="number" min={0} value={openingFloat} onChange={(e) => setOpeningFloat(+e.target.value)} /></div>
                <button className="btn" disabled={busy} onClick={open}>{t("Ouvrir la caisse")}</button>
              </div>
            </>
          )}
        </div>

        <div className="card">
          <h3>{t("Historique des clôtures")}</h3>
          <table>
            <thead><tr><th>{t("Utilisateur")}</th><th>{t("Ouverte")}</th><th>{t("Fermée")}</th><th>{t("Fond")}</th><th>{t("Attendu")}</th><th>{t("Compté")}</th><th>{t("Écart")}</th><th>{t("Statut")}</th></tr></thead>
            <tbody>
              {history.map((s) => (
                <tr key={s.id}>
                  <td>{s.userName}</td>
                  <td>{new Date(s.openedAt).toLocaleString(locale())}</td>
                  <td>{s.closedAt ? new Date(s.closedAt).toLocaleString(locale()) : '—'}</td>
                  <td>{money(s.openingFloat)}</td><td>{money(s.expectedCash)}</td>
                  <td>{s.countedCash != null ? money(s.countedCash) : '—'}</td>
                  <td style={{ color: (s.discrepancy ?? 0) !== 0 ? 'var(--red)' : 'var(--green)' }}>{s.discrepancy != null ? money(s.discrepancy) : '—'}</td>
                  <td><Badge value={s.status} /></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </>
  );
}

function Kpi({ label, value }: { label: string; value: string }) {
  return <div className="card stat"><div className="label">{label}</div><div className="value" style={{ fontSize: 18 }}>{value}</div></div>;
}
