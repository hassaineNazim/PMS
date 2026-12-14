import { useEffect, useRef, useState, type FormEvent } from 'react';
import dayjs from 'dayjs';
import { api, apiError } from '../api/client';
import type {
  ReservationDto, GuestDto, AvailableRoomDto, PagedResult, CheckInResult, MealPlan, FolioDto, FolioWindowDto,
  ChargeCategory, PaymentMethod, PaymentType, RatePlanDto, AccountDto, GroupDto, GuaranteeType, CancellationQuoteDto,
  FolioPayer, ChargeDto,
} from '../api/types';
import {
  MEAL_PLAN_LABELS, GUARANTEE_LABELS, CHARGE_CATEGORY_LABELS, PAYMENT_METHOD_LABELS, PAYMENT_TYPE_LABELS,
  ROOM_TYPE_LABELS, STAY_RULE_LABELS,
} from '../api/types';
import { PageHeader, Modal, Badge, money, saveBlob } from '../components/ui';
import { useAuth } from '../auth/AuthContext';
import { t } from '../i18n';

const MEAL_PLANS: MealPlan[] = ['RoomOnly', 'BedAndBreakfast', 'HalfBoard', 'FullBoard'];
const GUARANTEES: GuaranteeType[] = ['None', 'CreditCard', 'Deposit', 'CompanyAccount', 'Voucher'];
const STATUSES = ['', 'Confirmed', 'CheckedIn', 'CheckedOut', 'Cancelled', 'NoShow'];

export default function Reservations() {
  const { can } = useAuth();
  const [items, setItems] = useState<ReservationDto[]>([]);
  const [creating, setCreating] = useState(false);
  const [folioFor, setFolioFor] = useState<ReservationDto | null>(null);
  const [closing, setClosing] = useState<{ reservation: ReservationDto; mode: 'cancel' | 'noshow' } | null>(null);
  const [details, setDetails] = useState<ReservationDto | null>(null);
  const [status, setStatus] = useState('');
  const [search, setSearch] = useState('');
  const [error, setError] = useState('');

  function load() {
    api.get<ReservationDto[]>('/reservations')
      .then((r) => setItems(r.data)).catch((e) => setError(apiError(e)));
  }
  useEffect(load, []);

  async function checkIn(id: string) {
    try {
      const res = await api.post<CheckInResult>(`/checkin/${id}`, {});
      alert(t('Check-in effectué — facture {n} ({total}).', { n: res.data.invoiceNumber, total: money(res.data.invoiceTotal) }));
      load();
    } catch (e) { alert(apiError(e)); }
  }
  async function checkOut(id: string) {
    try { await api.post(`/checkout/${id}`); load(); } catch (e) { alert(apiError(e)); }
  }

  const q = search.trim().toLowerCase();
  const byStatus = status ? items.filter((r) => r.status === status) : items;
  const visible = q
    ? byStatus.filter((r) => [r.guestName, r.roomNumber, r.confirmationCode, r.companyAccountName, r.groupName, r.externalReference]
      .some((v) => v?.toLowerCase().includes(q)))
    : byStatus;

  return (
    <>
      <PageHeader title={t('Réservations')}>
        {can('reservations.manage') && <button className="btn" onClick={() => setCreating(true)}>+ {t('Nouvelle réservation')}</button>}
      </PageHeader>
      <div className="content">
        {error && <div className="error">{error}</div>}
        <div className="toolbar">
          <input placeholder={t('Rechercher (client, chambre, n° de confirmation, société…)')} value={search}
            onChange={(e) => setSearch(e.target.value)} style={{ maxWidth: 420 }} />
          <select value={status} onChange={(e) => setStatus(e.target.value)} style={{ maxWidth: 200 }}>
            {STATUSES.map((s) => <option key={s} value={s}>{s ? t(statusName(s)) : t('Tous les statuts')}</option>)}
          </select>
        </div>
        <div className="card scroll-x">
          <table>
            <thead><tr>
              <th>{t('N°')}</th><th>{t('Client')}</th><th>{t('Chambre')}</th><th>{t('Tarif')}</th><th>{t('Arrivée')}</th>
              <th>{t('Départ')}</th><th>{t('Total')}</th><th>{t('Statut')}</th><th></th>
            </tr></thead>
            <tbody>
              {visible.map((r) => (
                <tr key={r.id}>
                  <td><button className="btn secondary small" onClick={() => setDetails(r)}>{r.confirmationCode ?? '—'}</button></td>
                  <td>
                    {r.guestName}
                    {(r.companyAccountName || r.groupName || r.channelName) && (
                      <div className="muted" style={{ fontSize: 12 }}>
                        {[r.companyAccountName, r.agencyAccountName, r.groupName, r.channelName].filter(Boolean).join(' · ')}
                      </div>
                    )}
                  </td>
                  <td>{r.roomNumber} <span className="muted">({t(ROOM_TYPE_LABELS[r.roomType])})</span></td>
                  <td>
                    {r.ratePlanName ?? '—'}
                    {r.nonRefundable && <span className="cell-flag">{t('NRF')}</span>}
                    {r.depositRequired > r.depositPaid && r.status === 'Confirmed' && (
                      <div className="muted" style={{ fontSize: 12, color: 'var(--amber)' }}>
                        {t('Acompte dû')} {money(r.depositRequired - r.depositPaid)}{r.depositDueDate ? ` — ${r.depositDueDate}` : ''}
                      </div>
                    )}
                  </td>
                  <td>{r.checkIn}</td><td>{r.checkOut}</td>
                  <td>{money(r.totalAmount)}{r.cancellationFee > 0 && <div className="muted" style={{ fontSize: 12 }}>{t('Frais')} {money(r.cancellationFee)}</div>}</td>
                  <td><Badge value={r.status} /></td>
                  <td style={{ textAlign: 'end', whiteSpace: 'nowrap' }}>
                    {can('folios.view') && <button className="btn secondary small" onClick={() => setFolioFor(r)}>{t('Folio')}</button>}{' '}
                    {r.status === 'Confirmed' && can('frontdesk.checkin') && <button className="btn small" onClick={() => checkIn(r.id)}>{t('Check-in')}</button>}
                    {r.status === 'CheckedIn' && can('frontdesk.checkin') && <button className="btn small" onClick={() => checkOut(r.id)}>{t('Check-out')}</button>}{' '}
                    {r.status === 'Confirmed' && can('reservations.manage') && (
                      <>
                        <button className="btn secondary small" onClick={() => setClosing({ reservation: r, mode: 'noshow' })}>{t('No-show')}</button>{' '}
                        <button className="btn danger small" onClick={() => setClosing({ reservation: r, mode: 'cancel' })}>{t('Annuler')}</button>
                      </>
                    )}
                  </td>
                </tr>
              ))}
              {visible.length === 0 && <tr><td colSpan={9} className="muted">{t('Aucune réservation.')}</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
      {creating && <NewReservation onClose={() => setCreating(false)} onSaved={() => { setCreating(false); load(); }} />}
      {folioFor && <FolioModal reservation={folioFor} onClose={() => { setFolioFor(null); load(); }} />}
      {closing && <CloseModal {...closing} onClose={() => setClosing(null)} onDone={() => { setClosing(null); load(); }} />}
      {details && <DetailsModal reservation={details} onClose={() => setDetails(null)} />}
    </>
  );
}

function statusName(s: string) {
  return ({ Confirmed: 'Confirmée', CheckedIn: 'Arrivé', CheckedOut: 'Parti', Cancelled: 'Annulée', NoShow: 'No-show' } as Record<string, string>)[s] ?? s;
}

function DetailsModal({ reservation: r, onClose }: { reservation: ReservationDto; onClose: () => void }) {
  const rows: [string, string | null | undefined][] = [
    ['N° de confirmation', r.confirmationCode],
    ['Origine', r.source],
    ['Référence externe', r.externalReference],
    ['Plan tarifaire', r.ratePlanName],
    ['Tarif négocié / nuit', r.negotiatedRate != null ? money(r.negotiatedRate) : null],
    ['Société', r.companyAccountName],
    ['Agence', r.agencyAccountName],
    ['Groupe', r.groupName],
    ['Canal', r.channelName],
    ['Garantie', t(GUARANTEE_LABELS[r.guaranteeType]) + (r.guaranteeReference ? ` (${r.guaranteeReference})` : '')],
    ['Acompte demandé', r.depositRequired ? `${money(r.depositRequired)} — ${t('payé')} ${money(r.depositPaid)}` : null],
    ['Échéance acompte', r.depositDueDate],
    ['Conditions', r.nonRefundable ? t('Non remboursable') : r.cancellationDeadlineHours
      ? t('Annulation gratuite jusqu’à {h} h avant l’arrivée, puis {rule}', { h: r.cancellationDeadlineHours, rule: t(STAY_RULE_LABELS[r.cancellationPenalty]) })
      : t('Annulation gratuite')],
    ['Pénalité no-show', t(STAY_RULE_LABELS[r.noShowPenalty])],
    ['Motif d’annulation', r.cancellationReason],
    ['Notes', r.notes],
  ];
  return (
    <Modal title={`${r.guestName} — ${r.confirmationCode ?? ''}`} onClose={onClose}>
      {rows.filter(([, v]) => v).map(([k, v]) => <div key={k} className="kv"><span className="muted">{t(k)}</span><span>{v}</span></div>)}
      <div style={{ marginTop: 18, textAlign: 'end' }}><button className="btn" onClick={onClose}>{t('Fermer')}</button></div>
    </Modal>
  );
}

function NewReservation({ onClose, onSaved }: { onClose: () => void; onSaved: () => void }) {
  const { can } = useAuth();
  const [guests, setGuests] = useState<GuestDto[]>([]);
  const [guestSearch, setGuestSearch] = useState('');
  const [selectedGuest, setSelectedGuest] = useState<GuestDto | null>(null);
  const [plans, setPlans] = useState<RatePlanDto[]>([]);
  const [accounts, setAccounts] = useState<AccountDto[]>([]);
  const [groups, setGroups] = useState<GroupDto[]>([]);
  const [form, setForm] = useState({
    guestId: '', checkIn: dayjs().format('YYYY-MM-DD'), checkOut: dayjs().add(1, 'day').format('YYYY-MM-DD'),
    adults: 1, children: 0, mealPlan: 'RoomOnly' as MealPlan, ratePlanId: '', companyAccountId: '', agencyAccountId: '',
    groupBlockId: '', guaranteeType: 'None' as GuaranteeType, guaranteeReference: '', notes: '', source: 'Direct',
    overrideRestrictions: false,
  });
  const [available, setAvailable] = useState<AvailableRoomDto[] | null>(null);
  const [roomId, setRoomId] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    api.get<RatePlanDto[]>('/rate-plans').then((r) => setPlans(r.data.filter((p) => p.isActive))).catch(() => {});
    api.get<AccountDto[]>('/accounts').then((r) => setAccounts(r.data.filter((a) => a.isActive))).catch(() => {});
    if (can('groups.view')) api.get<GroupDto[]>('/groups').then((r) => setGroups(r.data.filter((g) => g.status !== 'Cancelled' && !g.releasedAt))).catch(() => {});
  }, []);

  // Server-side search: the hotel may have far more guests than one page holds.
  useEffect(() => {
    const ac = new AbortController();
    const timer = setTimeout(() => {
      api.get<PagedResult<GuestDto>>('/guests', { params: { search: guestSearch, pageSize: 15 }, signal: ac.signal })
        .then((r) => setGuests(r.data.items)).catch(() => {});
    }, 200);
    return () => { clearTimeout(timer); ac.abort(); };
  }, [guestSearch]);

  const set = <K extends keyof typeof form>(k: K, v: (typeof form)[K]) => { setForm((f) => ({ ...f, [k]: v })); };
  const plan = plans.find((p) => p.id === form.ratePlanId);
  const companies = accounts.filter((a) => a.type === 'Company');
  const agencies = accounts.filter((a) => a.type !== 'Company');

  async function searchAvailability() {
    setError(''); setAvailable(null); setRoomId('');
    try {
      const res = await api.post<AvailableRoomDto[]>('/reservations/availability', {
        checkIn: form.checkIn, checkOut: form.checkOut, ratePlanId: form.ratePlanId || null, groupBlockId: form.groupBlockId || null,
      });
      setAvailable(res.data);
    } catch (e) { setError(apiError(e)); }
  }

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (!form.guestId || !roomId) { setError(t('Sélectionnez un client et une chambre.')); return; }
    setBusy(true); setError('');
    try {
      await api.post('/reservations', {
        ...form, roomId,
        ratePlanId: form.ratePlanId || null, companyAccountId: form.companyAccountId || null,
        agencyAccountId: form.agencyAccountId || null, groupBlockId: form.groupBlockId || null,
        guaranteeReference: form.guaranteeReference || null, notes: form.notes || null,
      });
      onSaved();
    } catch (err) { setError(apiError(err)); } finally { setBusy(false); }
  }

  const hasRestrictions = available?.some((r) => r.restrictions && r.restrictions.length > 0);

  return (
    <Modal title={t('Nouvelle réservation')} onClose={onClose} wide>
      <form onSubmit={submit}>
        <div className="grid cols-3">
          <div>
            <label>{t('Client')}</label>
            <input value={guestSearch} onChange={(e) => setGuestSearch(e.target.value)} placeholder={t('Rechercher un client…')} autoFocus />
            <select style={{ marginTop: 6 }} value={form.guestId} required
              onChange={(e) => { set('guestId', e.target.value); setSelectedGuest(guests.find((g) => g.id === e.target.value) ?? null); }}>
              <option value="">— {t('Choisir')} —</option>
              {(selectedGuest && !guests.some((g) => g.id === selectedGuest.id) ? [selectedGuest, ...guests] : guests)
                .map((g) => <option key={g.id} value={g.id}>{g.fullName}{g.phone ? ` · ${g.phone}` : ''}</option>)}
            </select>
          </div>
          <div><label>{t('Arrivée')}</label><input type="date" value={form.checkIn} onChange={(e) => set('checkIn', e.target.value)} /></div>
          <div><label>{t('Départ')}</label><input type="date" value={form.checkOut} onChange={(e) => set('checkOut', e.target.value)} /></div>
          <div className="row">
            <div><label>{t('Adultes')}</label><input type="number" min={1} value={form.adults} onChange={(e) => set('adults', +e.target.value)} /></div>
            <div><label>{t('Enfants')}</label><input type="number" min={0} value={form.children} onChange={(e) => set('children', +e.target.value)} /></div>
          </div>
          <div>
            <label>{t('Plan tarifaire')}</label>
            <select value={form.ratePlanId} onChange={(e) => set('ratePlanId', e.target.value)}>
              <option value="">{t('Prix de la chambre (sans plan)')}</option>
              {plans.map((p) => <option key={p.id} value={p.id}>{p.code} — {p.name}</option>)}
            </select>
          </div>
          <div>
            <label>{t('Formule de pension')}</label>
            <select value={plan?.includedMealPlan ?? form.mealPlan} disabled={!!plan?.includedMealPlan}
              onChange={(e) => set('mealPlan', e.target.value as MealPlan)}>
              {MEAL_PLANS.map((m) => <option key={m} value={m}>{t(MEAL_PLAN_LABELS[m])}</option>)}
            </select>
          </div>
          <div>
            <label>{t('Société (facturation)')}</label>
            <select value={form.companyAccountId} onChange={(e) => set('companyAccountId', e.target.value)}>
              <option value="">—</option>
              {companies.map((a) => <option key={a.id} value={a.id}>{a.code} — {a.name}</option>)}
            </select>
          </div>
          <div>
            <label>{t('Agence / tour-opérateur')}</label>
            <select value={form.agencyAccountId} onChange={(e) => set('agencyAccountId', e.target.value)}>
              <option value="">—</option>
              {agencies.map((a) => <option key={a.id} value={a.id}>{a.code} — {a.name}</option>)}
            </select>
          </div>
          <div>
            <label>{t('Groupe')}</label>
            <select value={form.groupBlockId} onChange={(e) => set('groupBlockId', e.target.value)}>
              <option value="">—</option>
              {groups.map((g) => <option key={g.id} value={g.id}>{g.code} — {g.name}</option>)}
            </select>
          </div>
          <div>
            <label>{t('Garantie')}</label>
            <select value={form.guaranteeType} onChange={(e) => set('guaranteeType', e.target.value as GuaranteeType)}>
              {GUARANTEES.map((g) => <option key={g} value={g}>{t(GUARANTEE_LABELS[g])}</option>)}
            </select>
          </div>
          <div>
            <label>{t('Référence de garantie')}</label>
            <input value={form.guaranteeReference} onChange={(e) => set('guaranteeReference', e.target.value)}
              placeholder={t('N° d’autorisation, voucher… jamais le n° de carte')} />
          </div>
          <div>
            <label>{t('Origine')}</label>
            <select value={form.source} onChange={(e) => set('source', e.target.value)}>
              {['Direct', 'Phone', 'Email', 'Walk-in', 'Corporate', 'Agency'].map((s) => <option key={s} value={s}>{t(s)}</option>)}
            </select>
          </div>
        </div>
        {plan && (
          <div className="notice">
            {plan.kind === 'NonRefundable' ? t('Tarif non remboursable.') : plan.cancellationDeadlineHours
              ? t('Annulation gratuite jusqu’à {h} h avant l’arrivée, puis {rule}.', { h: plan.cancellationDeadlineHours, rule: t(STAY_RULE_LABELS[plan.cancellationPenalty]) })
              : t('Annulation gratuite.')}
            {plan.depositRule !== 'None' && ` ${t('Acompte')} : ${t(STAY_RULE_LABELS[plan.depositRule])}.`}
            {plan.requiresGuarantee && ` ${t('Garantie obligatoire.')}`}
            {plan.minNights > 1 && ` ${t('Séjour minimum {n} nuits.', { n: plan.minNights })}`}
          </div>
        )}
        <label>{t('Notes')}</label>
        <input value={form.notes} onChange={(e) => set('notes', e.target.value)} />

        <button type="button" className="btn secondary" style={{ marginTop: 12 }} onClick={searchAvailability}>
          {t('Rechercher les chambres disponibles')}
        </button>
        {available && (
          <div style={{ marginTop: 14 }}>
            {available.length === 0 && <div className="muted">{t('Aucune chambre disponible sur cette période.')}</div>}
            {available.map((r) => (
              <label key={r.roomId} className="check" style={{ cursor: 'pointer' }}>
                <input type="radio" name="room" checked={roomId === r.roomId} onChange={() => setRoomId(r.roomId)} />
                <span>
                  {t('Ch.')} {r.number} ({t(ROOM_TYPE_LABELS[r.type])}) — {money(r.pricePerNight)}/{t('nuit')} · <strong>{money(r.estimatedTotal)}</strong>
                  {r.restrictions?.map((m) => <span key={m} className="cell-flag">{m}</span>)}
                </span>
              </label>
            ))}
            {hasRestrictions && can('rates.override') && (
              <label className="check">
                <input type="checkbox" checked={form.overrideRestrictions} onChange={(e) => set('overrideRestrictions', e.target.checked)} />
                {t('Passer outre les restrictions (tracé dans le journal d’audit)')}
              </label>
            )}
          </div>
        )}
        {error && <div className="error">{error}</div>}
        <div style={{ marginTop: 18, display: 'flex', gap: 10, justifyContent: 'flex-end' }}>
          <button type="button" className="btn secondary" onClick={onClose}>{t('Annuler')}</button>
          <button className="btn" disabled={busy || !roomId || !form.guestId}>{busy ? '…' : t('Réserver')}</button>
        </div>
      </form>
    </Modal>
  );
}

function CloseModal({ reservation, mode, onClose, onDone }: {
  reservation: ReservationDto; mode: 'cancel' | 'noshow'; onClose: () => void; onDone: () => void;
}) {
  const { can } = useAuth();
  const [quote, setQuote] = useState<CancellationQuoteDto | null>(null);
  const [reason, setReason] = useState('');
  const [waive, setWaive] = useState(false);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (mode === 'cancel')
      api.get<CancellationQuoteDto>(`/reservations/${reservation.id}/cancellation-quote`).then((r) => setQuote(r.data)).catch((e) => setError(apiError(e)));
  }, [reservation.id, mode]);

  const guaranteed = reservation.guaranteeType !== 'None' || reservation.depositPaid > 0;

  async function submit() {
    setBusy(true); setError('');
    try {
      if (mode === 'cancel') await api.post(`/reservations/${reservation.id}/cancel`, { reason: reason || null, waiveFee: waive });
      else await api.post(`/reservations/${reservation.id}/no-show`, { waiveFee: waive });
      onDone();
    } catch (e) { setError(apiError(e)); } finally { setBusy(false); }
  }

  return (
    <Modal title={mode === 'cancel' ? t('Annuler la réservation') : t('Déclarer un no-show')} onClose={onClose}>
      <div className="kv"><span className="muted">{t('Client')}</span><span>{reservation.guestName}</span></div>
      <div className="kv"><span className="muted">{t('Séjour')}</span><span>{reservation.checkIn} → {reservation.checkOut}</span></div>
      {mode === 'cancel' && quote && (
        <div className={`notice ${quote.fee > 0 ? 'warn' : ''}`}>
          {quote.fee > 0
            ? t('Frais d’annulation : {fee}', { fee: money(quote.fee, quote.currency) })
            : t('Annulation sans frais')}
          {quote.freeCancellationUntil && <div className="muted">{t('Gratuite jusqu’au')} {dayjs(quote.freeCancellationUntil).format('YYYY-MM-DD HH:mm')}</div>}
          {quote.nonRefundable && <div>{t('Tarif non remboursable.')}</div>}
          {quote.depositPaid > 0 && <div className="muted">{t('Déjà versé')} : {money(quote.depositPaid, quote.currency)}</div>}
        </div>
      )}
      {mode === 'noshow' && (
        <div className={`notice ${guaranteed && reservation.noShowPenalty !== 'None' ? 'warn' : ''}`}>
          {guaranteed && reservation.noShowPenalty !== 'None'
            ? t('Réservation garantie : pénalité {rule} facturée.', { rule: t(STAY_RULE_LABELS[reservation.noShowPenalty]) })
            : t('Pas de garantie ou pas de pénalité : aucun frais ne sera facturé.')}
        </div>
      )}
      {mode === 'cancel' && (<><label>{t('Motif')}</label><input value={reason} onChange={(e) => setReason(e.target.value)} /></>)}
      {can('reservations.waive_fees') && (
        <label className="check"><input type="checkbox" checked={waive} onChange={(e) => setWaive(e.target.checked)} />{t('Offrir les frais (geste commercial)')}</label>
      )}
      {error && <div className="error">{error}</div>}
      <div style={{ marginTop: 18, display: 'flex', gap: 10, justifyContent: 'flex-end' }}>
        <button className="btn secondary" onClick={onClose}>{t('Retour')}</button>
        <button className="btn danger" disabled={busy} onClick={submit}>{busy ? '…' : t('Confirmer')}</button>
      </div>
    </Modal>
  );
}

const CHARGE_CATEGORIES: ChargeCategory[] = ['MiniBar', 'Restaurant', 'RoomService', 'Laundry', 'Telephone', 'Spa', 'Other', 'Adjustment'];
const METHODS: PaymentMethod[] = ['Cash', 'CIB', 'Edahabia', 'BankTransfer', 'Cheque', 'Other'];
const PTYPES: PaymentType[] = ['Deposit', 'Balance', 'Refund'];

function FolioModal({ reservation, onClose }: { reservation: ReservationDto; onClose: () => void }) {
  const { can } = useAuth();
  const [folio, setFolio] = useState<FolioDto | null>(null);
  const [accounts, setAccounts] = useState<AccountDto[]>([]);
  const [error, setError] = useState('');
  const [target, setTarget] = useState('');
  // charge form
  const [cat, setCat] = useState<ChargeCategory>('Restaurant');
  const [label, setLabel] = useState('');
  const [qty, setQty] = useState(1);
  const [unit, setUnit] = useState(0);
  // payment form
  const [amount, setAmount] = useState(0);
  const [method, setMethod] = useState<PaymentMethod>('Cash');
  const [ptype, setPtype] = useState<PaymentType>('Balance');
  // new folio
  const [adding, setAdding] = useState(false);
  const [newFolio, setNewFolio] = useState({ name: '', payer: 'Account' as FolioPayer, companyAccountId: '', carriesStay: true });

  function load() {
    api.get<FolioDto>(`/reservations/${reservation.id}/folio`).then((r) => {
      setFolio(r.data);
      const first = r.data.folios.find((f) => f.id === target) ?? r.data.folios[0];
      if (first) { setTarget(first.id); setAmount(Math.max(0, first.balanceDue)); }
    }).catch((e) => setError(apiError(e)));
  }
  useEffect(load, [reservation.id]);
  useEffect(() => { api.get<AccountDto[]>('/accounts').then((r) => setAccounts(r.data)).catch(() => {}); }, []);

  // One action at a time: a double click must not post a charge or payment twice.
  const running = useRef(false);
  const [actionBusy, setActionBusy] = useState(false);
  async function run(action: () => Promise<unknown>) {
    if (running.current) return;
    running.current = true; setActionBusy(true); setError('');
    try { await action(); load(); } catch (e) { setError(apiError(e)); }
    finally { running.current = false; setActionBusy(false); }
  }

  const addCharge = () => label && run(async () => {
    await api.post('/charges', { reservationId: reservation.id, category: cat, label, quantity: qty, unitPrice: unit, folioId: target || null });
    setLabel(''); setQty(1); setUnit(0);
  });
  const addPayment = () => run(async () => {
    const res = await api.post('/payments', { reservationId: reservation.id, amount, method, type: ptype, folioId: target || null });
    if (res.data.stampDuty > 0)
      alert(t('Paiement enregistré. Timbre fiscal : {stamp} à encaisser en plus — total à percevoir : {total}',
        { stamp: money(res.data.stampDuty), total: money(res.data.amount + res.data.stampDuty) }));
  });
  const moveCharge = (c: ChargeDto, folioId: string) => run(() => api.put(`/charges/${c.id}/folio`, { folioId }));
  const routeStay = (f: FolioWindowDto) => run(() => api.put(`/reservations/${reservation.id}/stay-folio`, { folioId: f.id }));
  const transfer = (f: FolioWindowDto) => {
    if (!confirm(t('Transférer le solde de « {name} » au compte débiteur ?', { name: f.name }))) return;
    run(() => api.post(`/folios/${f.id}/transfer-to-account`));
  };
  const issueInvoices = () => run(() => api.post(`/reservations/${reservation.id}/invoices`));
  const createFolio = () => run(async () => {
    await api.post(`/reservations/${reservation.id}/folios`, {
      ...newFolio, companyAccountId: newFolio.payer === 'Account' ? newFolio.companyAccountId || null : null,
    });
    setAdding(false); setNewFolio({ name: '', payer: 'Account', companyAccountId: '', carriesStay: true });
  });

  async function pdf(invoiceId: string, number: string) {
    try {
      const res = await api.get(`/invoices/${invoiceId}/pdf`, { responseType: 'blob' });
      saveBlob(res.data, `${number}.pdf`);
    } catch (e) { setError(apiError(e)); }
  }
  async function policeForm() {
    try {
      const res = await api.get(`/reports/police-form/${reservation.id}`, { responseType: 'blob' });
      saveBlob(res.data, 'fiche-police.pdf');
    } catch (e) { setError(apiError(e)); }
  }

  return (
    <Modal title={`${t('Folios')} — ${reservation.guestName} (${t('Ch.')} ${reservation.roomNumber})`} onClose={onClose} wide>
      {error && <div className="notice danger">{error}</div>}
      {!folio ? <div>{t('Chargement…')}</div> : (
        <div style={{ fontSize: 13 }}>
          <div className="card" style={{ marginBottom: 12 }}>
            <div className="kv bold"><span>{t('TOTAL DU SÉJOUR')}</span><span>{money(folio.total, folio.currency)}</span></div>
            <div className="kv"><span>{t('Payé')}</span><span>{money(folio.amountPaid, folio.currency)}</span></div>
            <div className="kv bold" style={{ color: folio.balanceDue > 0 ? 'var(--red)' : undefined }}>
              <span>{t('Reste à payer')}</span><span>{money(folio.balanceDue, folio.currency)}</span>
            </div>
            <div className="muted" style={{ marginTop: 4 }}>{t('Date hôtelière')} : {folio.businessDate}</div>
          </div>

          <div className="folio-cols">
            {folio.folios.map((f) => (
              <div key={f.id} className="card folio-col" style={{ borderColor: f.id === target ? 'var(--primary)' : undefined }}>
                <h3>
                  <span>#{f.number} {f.name}</span>
                  <span>
                    {f.payer === 'Account' && <span className="cell-info">{f.companyAccountName ?? t('Compte')}</span>}
                    {f.carriesStay && <span className="cell-info">{t('Hébergement')}</span>}
                  </span>
                </h3>
                {f.roomSubtotal > 0 && <div className="kv"><span>{t('Chambre')}</span><span>{money(f.roomSubtotal, folio.currency)}</span></div>}
                {f.mealPlanSubtotal > 0 && <div className="kv"><span>{t('Pension')}</span><span>{money(f.mealPlanSubtotal, folio.currency)}</span></div>}
                {f.charges.map((c) => (
                  <div key={c.id} className="kv">
                    <span>{c.label} <span className="muted">×{c.quantity} · {t(CHARGE_CATEGORY_LABELS[c.category])}</span></span>
                    <span style={{ whiteSpace: 'nowrap' }}>
                      {money(c.total, folio.currency)}
                      {can('folios.manage') && folio.folios.length > 1 && (
                        <select className="lang-select compact" value="" onChange={(e) => e.target.value && moveCharge(c, e.target.value)}
                          title={t('Déplacer vers un autre folio')} style={{ marginInlineStart: 6, padding: '2px 4px', fontSize: 11 }}>
                          <option value="">⇄</option>
                          {folio.folios.filter((o) => o.id !== f.id).map((o) => <option key={o.id} value={o.id}>#{o.number} {o.name}</option>)}
                        </select>
                      )}
                      {can('charges.post') && <button className="btn danger small" style={{ marginInlineStart: 4 }}
                        onClick={() => run(() => api.delete(`/charges/${c.id}`))}>×</button>}
                    </span>
                  </div>
                ))}
                <div className="kv"><span>{t('TVA')}</span><span>{money(f.taxAmount, folio.currency)}</span></div>
                {f.stampDuty > 0 && <div className="kv"><span>{t('Timbre fiscal')}</span><span>{money(f.stampDuty, folio.currency)}</span></div>}
                <div className="kv bold"><span>{t('Total')}</span><span>{money(f.total, folio.currency)}</span></div>
                {f.payments.map((p) => (
                  <div key={p.id} className="kv">
                    <span className="muted">{t(PAYMENT_TYPE_LABELS[p.type])} · {t(PAYMENT_METHOD_LABELS[p.method])}</span>
                    <span>−{money(p.amount, folio.currency)}
                      {can('payments.void') && <button className="btn danger small" style={{ marginInlineStart: 4 }}
                        onClick={() => run(() => api.delete(`/payments/${p.id}`))}>×</button>}
                    </span>
                  </div>
                ))}
                <div className="kv bold" style={{ color: f.balanceDue > 0 ? 'var(--red)' : 'var(--green)' }}>
                  <span>{t('Solde')}</span><span>{money(f.balanceDue, folio.currency)}</span>
                </div>
                {f.transferredToAccountAt && <div className="muted">{t('Transféré au compte débiteur le')} {dayjs(f.transferredToAccountAt).format('YYYY-MM-DD')}</div>}
                <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', marginTop: 8 }}>
                  <button className="btn secondary small" onClick={() => { setTarget(f.id); setAmount(Math.max(0, f.balanceDue)); }}>{t('Sélectionner')}</button>
                  {!f.carriesStay && can('folios.manage') && <button className="btn secondary small" onClick={() => routeStay(f)}>{t('Y facturer l’hébergement')}</button>}
                  {f.payer === 'Account' && !f.transferredToAccountAt && f.balanceDue > 0 && can('receivables.manage') &&
                    <button className="btn small" onClick={() => transfer(f)}>{t('Transférer au compte')}</button>}
                  {f.invoiceId && <button className="btn secondary small" onClick={() => pdf(f.invoiceId!, f.invoiceNumber ?? 'facture')}>PDF {f.invoiceNumber}</button>}
                </div>
              </div>
            ))}
          </div>

          {can('folios.manage') && (
            <div style={{ marginTop: 10 }}>
              {!adding ? (
                <button className="btn secondary small" onClick={() => setAdding(true)}>+ {t('Nouveau folio (société, extras séparés…)')}</button>
              ) : (
                <div className="card">
                  <div className="row">
                    <div><label>{t('Nom')}</label><input value={newFolio.name} onChange={(e) => setNewFolio({ ...newFolio, name: e.target.value })} placeholder={t('ex. Société, Extras')} /></div>
                    <div><label>{t('Payeur')}</label>
                      <select value={newFolio.payer} onChange={(e) => setNewFolio({ ...newFolio, payer: e.target.value as FolioPayer })}>
                        <option value="Guest">{t('Client')}</option><option value="Account">{t('Compte débiteur')}</option>
                      </select></div>
                    {newFolio.payer === 'Account' && (
                      <div><label>{t('Compte')}</label>
                        <select value={newFolio.companyAccountId} onChange={(e) => setNewFolio({ ...newFolio, companyAccountId: e.target.value })}>
                          <option value="">—</option>
                          {accounts.filter((a) => a.allowDirectBilling).map((a) => <option key={a.id} value={a.id}>{a.code} — {a.name}</option>)}
                        </select></div>
                    )}
                  </div>
                  <label className="check"><input type="checkbox" checked={newFolio.carriesStay} onChange={(e) => setNewFolio({ ...newFolio, carriesStay: e.target.checked })} />{t('Facturer l’hébergement et la pension sur ce folio')}</label>
                  <div style={{ display: 'flex', gap: 8, marginTop: 10 }}>
                    <button className="btn small" onClick={createFolio} disabled={!newFolio.name}>{t('Créer')}</button>
                    <button className="btn secondary small" onClick={() => setAdding(false)}>{t('Annuler')}</button>
                  </div>
                </div>
              )}
            </div>
          )}

          {can('charges.post') && (
            <>
              <h3 style={{ margin: '16px 0 6px' }}>{t('Poster une prestation sur le folio sélectionné')}</h3>
              <div className="row">
                <select value={cat} onChange={(e) => setCat(e.target.value as ChargeCategory)}>{CHARGE_CATEGORIES.map((c) => <option key={c} value={c}>{t(CHARGE_CATEGORY_LABELS[c])}</option>)}</select>
                <input placeholder={t('Désignation')} value={label} onChange={(e) => setLabel(e.target.value)} />
                <input type="number" min={1} style={{ maxWidth: 70 }} value={qty} onChange={(e) => setQty(+e.target.value)} />
                <input type="number" placeholder={t('P.U.')} value={unit} onChange={(e) => setUnit(+e.target.value)} />
                <button className="btn small" type="button" disabled={actionBusy || !label} onClick={addCharge}>{t('Ajouter')}</button>
              </div>
            </>
          )}
          {can('payments.post') && (
            <>
              <h3 style={{ margin: '14px 0 6px' }}>{t('Encaisser sur le folio sélectionné')}</h3>
              <div className="row">
                <input type="number" min={0} value={amount} onChange={(e) => setAmount(+e.target.value)} />
                <select value={method} onChange={(e) => setMethod(e.target.value as PaymentMethod)}>{METHODS.map((m) => <option key={m} value={m}>{t(PAYMENT_METHOD_LABELS[m])}</option>)}</select>
                <select value={ptype} onChange={(e) => setPtype(e.target.value as PaymentType)}>{PTYPES.map((p) => <option key={p} value={p}>{t(PAYMENT_TYPE_LABELS[p])}</option>)}</select>
                <button className="btn small" type="button" disabled={actionBusy || amount <= 0} onClick={addPayment}>{t('Encaisser')}</button>
              </div>
            </>
          )}

          <div style={{ marginTop: 18, display: 'flex', gap: 10, justifyContent: 'space-between', flexWrap: 'wrap' }}>
            <div style={{ display: 'flex', gap: 8 }}>
              {can('guests.view') && <button className="btn secondary" type="button" onClick={policeForm}>{t('Fiche de police (PDF)')}</button>}
              {can('folios.manage') && <button className="btn secondary" type="button" onClick={issueInvoices}>{t('Émettre les factures')}</button>}
            </div>
            <button className="btn" type="button" onClick={onClose}>{t('Fermer')}</button>
          </div>
        </div>
      )}
    </Modal>
  );
}
