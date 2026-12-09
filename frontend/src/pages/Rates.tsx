import { useEffect, useState, type FormEvent } from 'react';
import dayjs from 'dayjs';
import { api, apiError } from '../api/client';
import type {
  RatePeriodDto, RoomType, RatePlanDto, RatePlanKind, StayAmountRule, MealPlan, RestrictionDto, AccountDto,
} from '../api/types';
import { ROOM_TYPES, ROOM_TYPE_LABELS, RATE_PLAN_KIND_LABELS, STAY_RULE_LABELS, MEAL_PLAN_LABELS } from '../api/types';
import { PageHeader, Modal, money } from '../components/ui';
import { useAuth } from '../auth/AuthContext';
import { t } from '../i18n';

type Tab = 'plans' | 'restrictions' | 'seasons';

export default function Rates() {
  const [tab, setTab] = useState<Tab>('plans');
  return (
    <>
      <PageHeader title={t('Tarifs & restrictions')} />
      <div className="content">
        <div className="tabs">
          <button className={tab === 'plans' ? 'active' : ''} onClick={() => setTab('plans')}>{t('Plans tarifaires')}</button>
          <button className={tab === 'restrictions' ? 'active' : ''} onClick={() => setTab('restrictions')}>{t('Restrictions (calendrier)')}</button>
          <button className={tab === 'seasons' ? 'active' : ''} onClick={() => setTab('seasons')}>{t('Saisons (prix de base)')}</button>
        </div>
        {tab === 'plans' && <RatePlans />}
        {tab === 'restrictions' && <Restrictions />}
        {tab === 'seasons' && <Seasons />}
      </div>
    </>
  );
}

// ------------------------------------------------------------------ rate plans

const KINDS: RatePlanKind[] = ['Public', 'NonRefundable', 'Corporate', 'Package', 'Group'];
const RULES: StayAmountRule[] = ['None', 'FirstNight', 'Percent', 'FullStay'];
const MEALS: MealPlan[] = ['RoomOnly', 'BedAndBreakfast', 'HalfBoard', 'FullBoard'];

function describe(p: RatePlanDto) {
  const parts: string[] = [];
  if (p.priceAdjustmentPercent) parts.push(`${p.priceAdjustmentPercent > 0 ? '+' : ''}${p.priceAdjustmentPercent} %`);
  if (p.priceAdjustmentAmount) parts.push(`${p.priceAdjustmentAmount > 0 ? '+' : ''}${money(p.priceAdjustmentAmount)}/${t('nuit')}`);
  if (p.includedMealPlan) parts.push(t(MEAL_PLAN_LABELS[p.includedMealPlan]));
  if (p.minNights > 1) parts.push(t('min {n} nuits', { n: p.minNights }));
  if (p.maxNights) parts.push(t('max {n} nuits', { n: p.maxNights }));
  if (p.minAdvanceDays) parts.push(t('réservé {n} j à l’avance', { n: p.minAdvanceDays }));
  return parts.join(' · ') || t('Prix public');
}

function conditions(p: RatePlanDto) {
  if (p.kind === 'NonRefundable') return t('Non remboursable');
  const cancel = p.cancellationDeadlineHours
    ? t('Gratuit jusqu’à {h} h, puis {rule}', { h: p.cancellationDeadlineHours, rule: t(STAY_RULE_LABELS[p.cancellationPenalty]) })
    : p.cancellationPenalty === 'None' ? t('Annulation gratuite') : t(STAY_RULE_LABELS[p.cancellationPenalty]);
  const deposit = p.depositRule !== 'None' ? ` · ${t('Acompte')} ${t(STAY_RULE_LABELS[p.depositRule])}` : '';
  return cancel + deposit;
}

function RatePlans() {
  const { can } = useAuth();
  const [items, setItems] = useState<RatePlanDto[]>([]);
  const [editing, setEditing] = useState<RatePlanDto | 'new' | null>(null);
  const [error, setError] = useState('');

  function load() { api.get<RatePlanDto[]>('/rate-plans').then((r) => setItems(r.data)).catch((e) => setError(apiError(e))); }
  useEffect(load, []);

  async function remove(p: RatePlanDto) {
    if (!confirm(t('Supprimer le plan {code} ?', { code: p.code }))) return;
    try { await api.delete(`/rate-plans/${p.id}`); load(); } catch (e) { alert(apiError(e)); }
  }

  return (
    <>
      <div className="toolbar">
        <div className="muted">{t('Chaque plan part du prix de la chambre (saison comprise) et y applique son ajustement et ses conditions.')}</div>
        {can('rates.manage') && <button className="btn" onClick={() => setEditing('new')}>+ {t('Nouveau plan')}</button>}
      </div>
      {error && <div className="error">{error}</div>}
      <div className="card scroll-x">
        <table>
          <thead><tr><th>{t('Code')}</th><th>{t('Nom')}</th><th>{t('Type')}</th><th>{t('Prix')}</th><th>{t('Conditions')}</th><th>{t('Vente')}</th><th></th></tr></thead>
          <tbody>
            {items.map((p) => (
              <tr key={p.id} style={{ opacity: p.isActive ? 1 : 0.5 }}>
                <td><strong>{p.code}</strong></td>
                <td>{p.name}</td>
                <td>{t(RATE_PLAN_KIND_LABELS[p.kind])}</td>
                <td>{describe(p)}</td>
                <td>{conditions(p)}</td>
                <td>{p.isPublic ? t('Public / web') : t('Privé')}{!p.isActive && ` · ${t('inactif')}`}</td>
                <td style={{ textAlign: 'end', whiteSpace: 'nowrap' }}>
                  {can('rates.manage') && (<>
                    <button className="btn secondary small" onClick={() => setEditing(p)}>{t('Modifier')}</button>{' '}
                    <button className="btn danger small" onClick={() => remove(p)}>{t('Suppr.')}</button>
                  </>)}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {editing && <RatePlanForm plan={editing === 'new' ? null : editing} onClose={() => setEditing(null)} onSaved={() => { setEditing(null); load(); }} />}
    </>
  );
}

function RatePlanForm({ plan, onClose, onSaved }: { plan: RatePlanDto | null; onClose: () => void; onSaved: () => void }) {
  const [companies, setCompanies] = useState<AccountDto[]>([]);
  const [f, setF] = useState({
    code: plan?.code ?? '', name: plan?.name ?? '', description: plan?.description ?? '', kind: plan?.kind ?? 'Public' as RatePlanKind,
    isActive: plan?.isActive ?? true, isPublic: plan?.isPublic ?? true,
    priceAdjustmentPercent: plan?.priceAdjustmentPercent ?? 0, priceAdjustmentAmount: plan?.priceAdjustmentAmount ?? 0,
    includedMealPlan: (plan?.includedMealPlan ?? '') as MealPlan | '',
    minNights: plan?.minNights ?? 1, maxNights: plan?.maxNights ?? 0, minAdvanceDays: plan?.minAdvanceDays ?? 0,
    companyAccountId: plan?.companyAccountId ?? '', requiresGuarantee: plan?.requiresGuarantee ?? false,
    cancellationDeadlineHours: plan?.cancellationDeadlineHours ?? 24,
    cancellationPenalty: plan?.cancellationPenalty ?? 'FirstNight' as StayAmountRule, cancellationPenaltyPercent: plan?.cancellationPenaltyPercent ?? 0,
    noShowPenalty: plan?.noShowPenalty ?? 'FirstNight' as StayAmountRule, noShowPenaltyPercent: plan?.noShowPenaltyPercent ?? 0,
    depositRule: plan?.depositRule ?? 'None' as StayAmountRule, depositPercent: plan?.depositPercent ?? 0, depositDueDays: plan?.depositDueDays ?? 0,
  });
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  useEffect(() => { api.get<AccountDto[]>('/accounts', { params: { type: 'Company' } }).then((r) => setCompanies(r.data)).catch(() => {}); }, []);
  const set = <K extends keyof typeof f>(k: K, v: (typeof f)[K]) => setF((s) => ({ ...s, [k]: v }));

  async function submit(e: FormEvent) {
    e.preventDefault(); setBusy(true); setError('');
    const body = {
      ...f, description: f.description || null, includedMealPlan: f.includedMealPlan || null,
      maxNights: f.maxNights || null, companyAccountId: f.companyAccountId || null,
    };
    try {
      if (plan) await api.put(`/rate-plans/${plan.id}`, body); else await api.post('/rate-plans', body);
      onSaved();
    } catch (err) { setError(apiError(err)); } finally { setBusy(false); }
  }


  return (
    <Modal title={plan ? `${plan.code} — ${plan.name}` : t('Nouveau plan tarifaire')} onClose={onClose} wide>
      <form onSubmit={submit}>
        <div className="grid cols-3">
          <div><label>{t('Code')}</label><input value={f.code} onChange={(e) => set('code', e.target.value.toUpperCase())} required maxLength={20} /></div>
          <div><label>{t('Nom')}</label><input value={f.name} onChange={(e) => set('name', e.target.value)} required /></div>
          <div><label>{t('Type')}</label>
            <select value={f.kind} onChange={(e) => set('kind', e.target.value as RatePlanKind)}>{KINDS.map((k) => <option key={k} value={k}>{t(RATE_PLAN_KIND_LABELS[k])}</option>)}</select></div>
          <div><label>{t('Ajustement (%)')}</label><input type="number" step="0.5" value={f.priceAdjustmentPercent} onChange={(e) => set('priceAdjustmentPercent', +e.target.value)} /></div>
          <div><label>{t('Ajustement par nuit (montant)')}</label><input type="number" value={f.priceAdjustmentAmount} onChange={(e) => set('priceAdjustmentAmount', +e.target.value)} /></div>
          <div><label>{t('Pension incluse (forfait)')}</label>
            <select value={f.includedMealPlan} onChange={(e) => set('includedMealPlan', e.target.value as MealPlan | '')}>
              <option value="">—</option>{MEALS.map((m) => <option key={m} value={m}>{t(MEAL_PLAN_LABELS[m])}</option>)}
            </select></div>
          <div><label>{t('Nuits minimum')}</label><input type="number" min={1} value={f.minNights} onChange={(e) => set('minNights', +e.target.value)} /></div>
          <div><label>{t('Nuits maximum (0 = illimité)')}</label><input type="number" min={0} value={f.maxNights} onChange={(e) => set('maxNights', +e.target.value)} /></div>
          <div><label>{t('Réservation à l’avance (jours)')}</label><input type="number" min={0} value={f.minAdvanceDays} onChange={(e) => set('minAdvanceDays', +e.target.value)} /></div>
          <div><label>{t('Société (tarif négocié)')}</label>
            <select value={f.companyAccountId} onChange={(e) => set('companyAccountId', e.target.value)}>
              <option value="">—</option>{companies.map((c) => <option key={c.id} value={c.id}>{c.code} — {c.name}</option>)}
            </select></div>
          <div><label>{t('Délai d’annulation gratuite (heures avant l’arrivée)')}</label>
            <input type="number" min={0} value={f.cancellationDeadlineHours} onChange={(e) => set('cancellationDeadlineHours', +e.target.value)} disabled={f.kind === 'NonRefundable'} /></div>
          <div><label>{t('Acompte dû (jours après réservation)')}</label><input type="number" min={0} value={f.depositDueDays} onChange={(e) => set('depositDueDays', +e.target.value)} /></div>
        </div>
        <div className="grid cols-3">
          <Rule label={t('Pénalité d’annulation tardive')} rule={f.cancellationPenalty} pct={f.cancellationPenaltyPercent}
            onRule={(r) => set('cancellationPenalty', r)} onPct={(n) => set('cancellationPenaltyPercent', n)} />
          <Rule label={t('Pénalité de no-show')} rule={f.noShowPenalty} pct={f.noShowPenaltyPercent}
            onRule={(r) => set('noShowPenalty', r)} onPct={(n) => set('noShowPenaltyPercent', n)} />
          <Rule label={t('Acompte demandé')} rule={f.depositRule} pct={f.depositPercent}
            onRule={(r) => set('depositRule', r)} onPct={(n) => set('depositPercent', n)} />
        </div>
        <label>{t('Description (affichée sur le moteur de réservation)')}</label>
        <input value={f.description} onChange={(e) => set('description', e.target.value)} />
        <div style={{ display: 'flex', gap: 22, flexWrap: 'wrap' }}>
          <label className="check"><input type="checkbox" checked={f.isActive} onChange={(e) => set('isActive', e.target.checked)} />{t('Actif')}</label>
          <label className="check"><input type="checkbox" checked={f.isPublic && !f.companyAccountId} disabled={!!f.companyAccountId} onChange={(e) => set('isPublic', e.target.checked)} />{t('Vendu au public (moteur web, canaux)')}</label>
          <label className="check"><input type="checkbox" checked={f.requiresGuarantee} onChange={(e) => set('requiresGuarantee', e.target.checked)} />{t('Garantie obligatoire')}</label>
        </div>
        {error && <div className="error">{error}</div>}
        <div style={{ marginTop: 18, display: 'flex', gap: 10, justifyContent: 'flex-end' }}>
          <button type="button" className="btn secondary" onClick={onClose}>{t('Annuler')}</button>
          <button className="btn" disabled={busy}>{busy ? '…' : t('Enregistrer')}</button>
        </div>
      </form>
    </Modal>
  );
}

function Rule({ label, rule, pct, onRule, onPct }: { label: string; rule: StayAmountRule; pct: number; onRule: (r: StayAmountRule) => void; onPct: (n: number) => void }) {
  return (
    <div className="row">
      <div><label>{label}</label>
        <select value={rule} onChange={(e) => onRule(e.target.value as StayAmountRule)}>{RULES.map((r) => <option key={r} value={r}>{t(STAY_RULE_LABELS[r])}</option>)}</select></div>
      {rule === 'Percent' && <div style={{ maxWidth: 110 }}><label>%</label><input type="number" min={0} max={100} value={pct} onChange={(e) => onPct(+e.target.value)} /></div>}
    </div>
  );
}

// ------------------------------------------------------------------ restrictions

const DAYS = [1, 2, 3, 4, 5, 6, 0];
const DAY_NAMES: Record<number, string> = { 0: 'Dim', 1: 'Lun', 2: 'Mar', 3: 'Mer', 4: 'Jeu', 5: 'Ven', 6: 'Sam' };

function Restrictions() {
  const { can } = useAuth();
  const [from, setFrom] = useState(dayjs().format('YYYY-MM-DD'));
  const [items, setItems] = useState<RestrictionDto[]>([]);
  const [plans, setPlans] = useState<RatePlanDto[]>([]);
  const [error, setError] = useState('');
  const [bulk, setBulk] = useState(false);
  const days = Array.from({ length: 21 }, (_, i) => dayjs(from).add(i, 'day'));

  function load() {
    api.get<RestrictionDto[]>('/restrictions', { params: { from, to: dayjs(from).add(21, 'day').format('YYYY-MM-DD') } })
      .then((r) => setItems(r.data)).catch((e) => setError(apiError(e)));
  }
  useEffect(load, [from]);
  useEffect(() => { api.get<RatePlanDto[]>('/rate-plans').then((r) => setPlans(r.data)).catch(() => {}); }, []);

  const scopes: { key: string; label: string; roomType: RoomType | null; planId: string | null }[] = [
    { key: 'all', label: t('Tout l’hôtel'), roomType: null, planId: null },
    ...ROOM_TYPES.map((rt) => ({ key: rt, label: t(ROOM_TYPE_LABELS[rt]), roomType: rt, planId: null })),
    ...plans.map((p) => ({ key: p.id, label: `${t('Plan')} ${p.code}`, roomType: null, planId: p.id })),
  ];

  function cell(date: string, roomType: RoomType | null, planId: string | null) {
    const r = items.find((x) => x.date === date && (x.roomType ?? null) === roomType && (x.ratePlanId ?? null) === planId);
    if (!r) return null;
    return (
      <>
        {r.stopSell && <span className="cell-flag">{t('FERMÉ')}</span>}
        {r.closedToArrival && <span className="cell-flag">CTA</span>}
        {r.closedToDeparture && <span className="cell-flag">CTD</span>}
        {r.minStay && <span className="cell-info">≥{r.minStay}</span>}
        {r.maxStay && <span className="cell-info">≤{r.maxStay}</span>}
      </>
    );
  }

  return (
    <>
      <div className="toolbar">
        <div className="row" style={{ maxWidth: 420, alignItems: 'center' }}>
          <button className="btn secondary small" onClick={() => setFrom(dayjs(from).subtract(21, 'day').format('YYYY-MM-DD'))}>‹</button>
          <input type="date" value={from} onChange={(e) => setFrom(e.target.value)} />
          <button className="btn secondary small" onClick={() => setFrom(dayjs(from).add(21, 'day').format('YYYY-MM-DD'))}>›</button>
        </div>
        {can('rates.manage') && <button className="btn" onClick={() => setBulk(true)}>{t('Modifier en masse')}</button>}
      </div>
      <div className="muted" style={{ marginBottom: 10, fontSize: 12 }}>
        {t('FERMÉ = stop sell · CTA = arrivée interdite · CTD = départ interdit · ≥n = séjour minimum · ≤n = séjour maximum')}
      </div>
      {error && <div className="error">{error}</div>}
      <div className="card scroll-x">
        <table className="dense">
          <thead>
            <tr>
              <th className="left"></th>
              {days.map((d) => <th key={d.format()}>{t(DAY_NAMES[d.day()])}<br />{d.format('DD/MM')}</th>)}
            </tr>
          </thead>
          <tbody>
            {scopes.map((s) => (
              <tr key={s.key}>
                <td className="left">{s.label}</td>
                {days.map((d) => <td key={d.format()}>{cell(d.format('YYYY-MM-DD'), s.roomType, s.planId)}</td>)}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {bulk && <BulkRestrictions plans={plans} from={from} onClose={() => setBulk(false)} onSaved={() => { setBulk(false); load(); }} />}
    </>
  );
}

function BulkRestrictions({ plans, from, onClose, onSaved }: { plans: RatePlanDto[]; from: string; onClose: () => void; onSaved: () => void }) {
  const [f, setF] = useState({
    from, to: dayjs(from).add(6, 'day').format('YYYY-MM-DD'), days: [...DAYS], roomType: '' as RoomType | '', ratePlanId: '',
    minStay: 0, maxStay: 0, closedToArrival: false, closedToDeparture: false, stopSell: false, clear: false,
  });
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const set = <K extends keyof typeof f>(k: K, v: (typeof f)[K]) => setF((s) => ({ ...s, [k]: v }));

  async function submit(e: FormEvent) {
    e.preventDefault(); setBusy(true); setError('');
    try {
      await api.post('/restrictions/bulk', {
        from: f.from, to: f.to, daysOfWeek: f.days.length === 7 ? null : f.days, roomType: f.roomType || null,
        ratePlanId: f.ratePlanId || null, minStay: f.minStay || null, maxStay: f.maxStay || null,
        closedToArrival: f.closedToArrival, closedToDeparture: f.closedToDeparture, stopSell: f.stopSell, clear: f.clear,
      });
      onSaved();
    } catch (err) { setError(apiError(err)); } finally { setBusy(false); }
  }

  return (
    <Modal title={t('Restrictions en masse')} onClose={onClose}>
      <form onSubmit={submit}>
        <div className="row">
          <div><label>{t('Du')}</label><input type="date" value={f.from} onChange={(e) => set('from', e.target.value)} /></div>
          <div><label>{t('Au (inclus)')}</label><input type="date" value={f.to} onChange={(e) => set('to', e.target.value)} /></div>
        </div>
        <label>{t('Jours de la semaine')}</label>
        <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap' }}>
          {DAYS.map((d) => (
            <label key={d} className="check" style={{ marginTop: 0 }}>
              <input type="checkbox" checked={f.days.includes(d)} onChange={(e) => set('days', e.target.checked ? [...f.days, d] : f.days.filter((x) => x !== d))} />
              {t(DAY_NAMES[d])}
            </label>
          ))}
        </div>
        <div className="row">
          <div><label>{t('Type de chambre')}</label>
            <select value={f.roomType} onChange={(e) => set('roomType', e.target.value as RoomType | '')}>
              <option value="">{t('Tous')}</option>{ROOM_TYPES.map((r) => <option key={r} value={r}>{t(ROOM_TYPE_LABELS[r])}</option>)}
            </select></div>
          <div><label>{t('Plan tarifaire')}</label>
            <select value={f.ratePlanId} onChange={(e) => set('ratePlanId', e.target.value)}>
              <option value="">{t('Tous')}</option>{plans.map((p) => <option key={p.id} value={p.id}>{p.code}</option>)}
            </select></div>
        </div>
        <label className="check"><input type="checkbox" checked={f.clear} onChange={(e) => set('clear', e.target.checked)} />{t('Supprimer les restrictions de cette sélection')}</label>
        {!f.clear && (<>
          <div className="row">
            <div><label>{t('Séjour minimum')}</label><input type="number" min={0} value={f.minStay} onChange={(e) => set('minStay', +e.target.value)} /></div>
            <div><label>{t('Séjour maximum')}</label><input type="number" min={0} value={f.maxStay} onChange={(e) => set('maxStay', +e.target.value)} /></div>
          </div>
          <label className="check"><input type="checkbox" checked={f.stopSell} onChange={(e) => set('stopSell', e.target.checked)} />{t('Fermer à la vente (stop sell)')}</label>
          <label className="check"><input type="checkbox" checked={f.closedToArrival} onChange={(e) => set('closedToArrival', e.target.checked)} />{t('Arrivée interdite (CTA)')}</label>
          <label className="check"><input type="checkbox" checked={f.closedToDeparture} onChange={(e) => set('closedToDeparture', e.target.checked)} />{t('Départ interdit (CTD)')}</label>
        </>)}
        {error && <div className="error">{error}</div>}
        <div style={{ marginTop: 18, display: 'flex', gap: 10, justifyContent: 'flex-end' }}>
          <button type="button" className="btn secondary" onClick={onClose}>{t('Annuler')}</button>
          <button className="btn" disabled={busy}>{busy ? '…' : t('Appliquer')}</button>
        </div>
      </form>
    </Modal>
  );
}

// ------------------------------------------------------------------ seasons

function Seasons() {
  const { can } = useAuth();
  const [items, setItems] = useState<RatePeriodDto[]>([]);
  const [editing, setEditing] = useState<RatePeriodDto | null>(null);
  const [creating, setCreating] = useState(false);
  const [error, setError] = useState('');

  function load() { api.get<RatePeriodDto[]>('/rates').then((r) => setItems(r.data)).catch((e) => setError(apiError(e))); }
  useEffect(load, []);

  async function remove(id: string) {
    if (!confirm(t('Supprimer cette période tarifaire ?'))) return;
    try { await api.delete(`/rates/${id}`); load(); } catch (e) { alert(apiError(e)); }
  }

  return (
    <>
      <div className="toolbar">
        <div className="muted">{t('Les saisons remplacent le prix de base des chambres sur leurs dates.')}</div>
        {can('rates.manage') && <button className="btn" onClick={() => setCreating(true)}>+ {t('Nouvelle période')}</button>}
      </div>
      {error && <div className="error">{error}</div>}
      <div className="card">
        <table>
          <thead><tr><th>{t('Nom')}</th><th>{t('Type de chambre')}</th><th>{t('Début')}</th><th>{t('Fin')}</th><th>{t('Prix / nuit')}</th><th>{t('Priorité')}</th><th></th></tr></thead>
          <tbody>
            {items.map((p) => (
              <tr key={p.id}>
                <td>{p.name}</td><td>{p.roomType ? t(ROOM_TYPE_LABELS[p.roomType]) : t('Toutes')}</td><td>{p.startDate}</td><td>{p.endDate}</td>
                <td>{money(p.pricePerNight)}</td><td>{p.priority}</td>
                <td style={{ textAlign: 'end' }}>
                  {can('rates.manage') && (<>
                    <button className="btn secondary small" onClick={() => setEditing(p)}>{t('Modifier')}</button>{' '}
                    <button className="btn danger small" onClick={() => remove(p.id)}>{t('Suppr.')}</button>
                  </>)}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {(creating || editing) && (
        <SeasonForm period={editing} onClose={() => { setCreating(false); setEditing(null); }} onSaved={() => { setCreating(false); setEditing(null); load(); }} />
      )}
    </>
  );
}

function SeasonForm({ period, onClose, onSaved }: { period: RatePeriodDto | null; onClose: () => void; onSaved: () => void }) {
  const [form, setForm] = useState({
    name: period?.name ?? '', roomType: period?.roomType ?? '', startDate: period?.startDate ?? '',
    endDate: period?.endDate ?? '', pricePerNight: period?.pricePerNight ?? 0, priority: period?.priority ?? 0,
  });
  const [error, setError] = useState(''); const [busy, setBusy] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault(); setBusy(true); setError('');
    const body = { ...form, roomType: form.roomType || null };
    try {
      if (period) await api.put(`/rates/${period.id}`, body); else await api.post('/rates', body);
      onSaved();
    } catch (err) { setError(apiError(err)); } finally { setBusy(false); }
  }

  return (
    <Modal title={period ? period.name : t('Nouvelle période tarifaire')} onClose={onClose}>
      <form onSubmit={submit}>
        <label>{t('Nom (ex. Haute saison)')}</label>
        <input value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} required />
        <label>{t('Type de chambre')}</label>
        <select value={form.roomType} onChange={(e) => setForm({ ...form, roomType: e.target.value as RoomType | '' })}>
          <option value="">{t('Toutes')}</option>
          {ROOM_TYPES.map((rt) => <option key={rt} value={rt}>{t(ROOM_TYPE_LABELS[rt])}</option>)}
        </select>
        <div className="row">
          <div><label>{t('Début')}</label><input type="date" value={form.startDate} onChange={(e) => setForm({ ...form, startDate: e.target.value })} required /></div>
          <div><label>{t('Fin')}</label><input type="date" value={form.endDate} onChange={(e) => setForm({ ...form, endDate: e.target.value })} required /></div>
        </div>
        <div className="row">
          <div><label>{t('Prix / nuit')}</label><input type="number" min={0} value={form.pricePerNight} onChange={(e) => setForm({ ...form, pricePerNight: +e.target.value })} /></div>
          <div><label>{t('Priorité')}</label><input type="number" value={form.priority} onChange={(e) => setForm({ ...form, priority: +e.target.value })} /></div>
        </div>
        {error && <div className="error">{error}</div>}
        <div style={{ marginTop: 18, display: 'flex', gap: 10, justifyContent: 'flex-end' }}>
          <button type="button" className="btn secondary" onClick={onClose}>{t('Annuler')}</button>
          <button className="btn" disabled={busy}>{busy ? '…' : t('Enregistrer')}</button>
        </div>
      </form>
    </Modal>
  );
}
