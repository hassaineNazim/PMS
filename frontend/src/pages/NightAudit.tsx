import { useEffect, useState } from 'react';
import dayjs from 'dayjs';
import { api, apiError } from '../api/client';
import type { NightAuditPrecheckDto, NightAuditDto, PendingStayDto } from '../api/types';
import { PageHeader, money } from '../components/ui';
import { useAuth } from '../auth/AuthContext';
import { t } from '../i18n';

export default function NightAudit() {
  const { can, refresh } = useAuth();
  const [check, setCheck] = useState<NightAuditPrecheckDto | null>(null);
  const [history, setHistory] = useState<NightAuditDto[]>([]);
  const [markNoShows, setMarkNoShows] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [done, setDone] = useState<NightAuditDto | null>(null);

  function load() {
    api.get<NightAuditPrecheckDto>('/night-audit/precheck').then((r) => setCheck(r.data)).catch((e) => setError(apiError(e)));
    api.get<NightAuditDto[]>('/night-audit/history').then((r) => setHistory(r.data)).catch(() => {});
  }
  useEffect(load, []);

  async function run() {
    if (!check || !confirm(t('Clôturer la journée du {d} ? Les écritures de cette date ne pourront plus être modifiées.', { d: check.businessDate }))) return;
    setBusy(true); setError('');
    try {
      const res = await api.post<NightAuditDto>('/night-audit/run', { markNoShows });
      setDone(res.data);
      await refresh();
      load();
    } catch (e) { setError(apiError(e)); } finally { setBusy(false); }
  }

  const blocking = check ? check.pendingDepartures.length > 0 || !check.dayIsOver || (!markNoShows && check.pendingArrivals.length > 0) : true;

  return (
    <>
      <PageHeader title={t('Audit de nuit')} />
      <div className="content">
        {error && <div className="notice danger">{error}</div>}
        {done && (
          <div className="notice">
            {t('Journée du {d} clôturée. Nouvelle date hôtelière : {n}.', { d: done.businessDate, n: dayjs(done.businessDate).add(1, 'day').format('YYYY-MM-DD') })}
          </div>
        )}
        {check && (
          <div className="grid cols-2">
            <div className="card">
              <h3 style={{ marginTop: 0 }}>{t('Journée à clôturer')} : {check.businessDate}</h3>
              <div className="muted">{t('Date locale actuelle')} : {check.localDate}</div>
              {!check.dayIsOver && <div className="notice warn">{t('La journée hôtelière n’est pas encore terminée : la clôture est possible à partir de 20 h.')}</div>}
              <Section title={t('Départs non traités (bloquant)')} items={check.pendingDepartures} danger />
              <Section title={t('Arrivées non présentées (deviendront no-show)')} items={check.pendingArrivals} />
              <Section title={t('Acomptes en retard')} items={check.overdueDeposits} deposit />
              {check.openCashSessions > 0 && <div className="notice warn">{t('{n} caisse(s) encore ouverte(s).', { n: check.openCashSessions })}</div>}
              {check.groupsToRelease.length > 0 && <div className="notice">{t('Blocs de groupe libérés à la clôture (date limite atteinte)')} : {check.groupsToRelease.join(', ')}</div>}
              {can('nightaudit.run') && (
                <>
                  <label className="check"><input type="checkbox" checked={markNoShows} onChange={(e) => setMarkNoShows(e.target.checked)} />{t('Passer automatiquement les arrivées non présentées en no-show (avec pénalité si garanties)')}</label>
                  <button className="btn" style={{ marginTop: 14 }} disabled={busy || blocking} onClick={run}>
                    {busy ? '…' : t('Lancer l’audit de nuit')}
                  </button>
                </>
              )}
            </div>
            <div className="card">
              <h3 style={{ marginTop: 0 }}>{t('Dernière clôture')}</h3>
              {history[0] ? <Report a={history[0]} /> : <div className="muted">{t('Aucun audit pour le moment.')}</div>}
            </div>
          </div>
        )}
        <div className="card scroll-x" style={{ marginTop: 16 }}>
          <h3 style={{ marginTop: 0 }}>{t('Historique')}</h3>
          <table>
            <thead><tr>
              <th>{t('Date')}</th><th>{t('Occupation')}</th><th>{t('ADR')}</th><th>{t('RevPAR')}</th><th>{t('Hébergement')}</th>
              <th>{t('Extras')}</th><th>{t('Encaissements')}</th><th>{t('Arr./Dép.')}</th><th>{t('No-show')}</th><th>{t('Par')}</th>
            </tr></thead>
            <tbody>
              {history.map((a) => (
                <tr key={a.id}>
                  <td>{a.businessDate}</td>
                  <td>{a.roomsOccupied}/{a.roomsAvailable} ({a.occupancyRate} %)</td>
                  <td>{money(a.averageDailyRate)}</td><td>{money(a.revPar)}</td>
                  <td>{money(a.roomRevenue + a.mealPlanRevenue)}</td><td>{money(a.extrasRevenue)}</td>
                  <td>{money(a.paymentsTotal)}</td><td>{a.arrivals}/{a.departures}</td><td>{a.noShows}</td>
                  <td>{a.userName}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </>
  );
}

function Section({ title, items, danger, deposit }: { title: string; items: PendingStayDto[]; danger?: boolean; deposit?: boolean }) {
  if (items.length === 0) return null;
  return (
    <div className={`notice ${danger ? 'danger' : 'warn'}`}>
      <strong>{title} ({items.length})</strong>
      {items.map((s) => (
        <div key={s.reservationId} className="kv">
          <span>{s.confirmationCode} · {s.guestName} · {t('Ch.')} {s.roomNumber}</span>
          <span>{deposit ? `${money(s.depositRequired - s.depositPaid)} (${s.depositDueDate})` : `${s.checkIn} → ${s.checkOut}`}</span>
        </div>
      ))}
    </div>
  );
}

function Report({ a }: { a: NightAuditDto }) {
  const rows: [string, string][] = [
    ['Date hôtelière', a.businessDate],
    ['Chambres occupées', `${a.roomsOccupied} / ${a.roomsAvailable}`],
    ['Taux d’occupation', `${a.occupancyRate} %`],
    ['Prix moyen (ADR)', money(a.averageDailyRate)],
    ['RevPAR', money(a.revPar)],
    ['CA hébergement', money(a.roomRevenue)],
    ['CA pension', money(a.mealPlanRevenue)],
    ['CA extras', money(a.extrasRevenue)],
    ['Encaissements', money(a.paymentsTotal)],
    ['Arrivées / départs', `${a.arrivals} / ${a.departures}`],
    ['No-shows / annulations', `${a.noShows} / ${a.cancellations}`],
    ['Clôturé par', `${a.userName} — ${dayjs(a.completedAt).format('YYYY-MM-DD HH:mm')}`],
  ];
  return <>{rows.map(([k, v]) => <div key={k} className="kv"><span className="muted">{t(k)}</span><span>{v}</span></div>)}</>;
}
