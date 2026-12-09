import { useEffect, useState, type FormEvent } from 'react';
import dayjs from 'dayjs';
import { api, apiError } from '../api/client';
import type { GroupDto, GroupStatus, MealPlan, RoomType, AccountDto, RoomingLineResult } from '../api/types';
import { ROOM_TYPES, ROOM_TYPE_LABELS, MEAL_PLAN_LABELS } from '../api/types';
import { PageHeader, Modal, Badge, money } from '../components/ui';
import { useAuth } from '../auth/AuthContext';
import { t } from '../i18n';

const MEALS: MealPlan[] = ['RoomOnly', 'BedAndBreakfast', 'HalfBoard', 'FullBoard'];

export default function Groups() {
  const { can } = useAuth();
  const [items, setItems] = useState<GroupDto[]>([]);
  const [editing, setEditing] = useState<GroupDto | 'new' | null>(null);
  const [rooming, setRooming] = useState<GroupDto | null>(null);
  const [error, setError] = useState('');

  function load() { api.get<GroupDto[]>('/groups').then((r) => setItems(r.data)).catch((e) => setError(apiError(e))); }
  useEffect(load, []);

  async function action(g: GroupDto, what: 'release' | 'cancel') {
    const msg = what === 'release'
      ? t('Libérer les chambres non utilisées du groupe {c} ?', { c: g.code })
      : t('Annuler le groupe {c} et ses réservations non arrivées (sans frais) ?', { c: g.code });
    if (!confirm(msg)) return;
    try { await api.post(`/groups/${g.id}/${what}`); load(); } catch (e) { alert(apiError(e)); }
  }

  return (
    <>
      <PageHeader title={t('Groupes & allotements')}>
        {can('groups.manage') && <button className="btn" onClick={() => setEditing('new')}>+ {t('Nouveau groupe')}</button>}
      </PageHeader>
      <div className="content">
        {error && <div className="error">{error}</div>}
        <div className="card scroll-x">
          <table>
            <thead><tr><th>{t('Code')}</th><th>{t('Groupe')}</th><th>{t('Dates')}</th><th>{t('Date limite')}</th><th>{t('Bloc')}</th><th>{t('Pick-up')}</th><th>{t('CA prévu')}</th><th>{t('Statut')}</th><th></th></tr></thead>
            <tbody>
              {items.map((g) => (
                <tr key={g.id}>
                  <td><strong>{g.code}</strong></td>
                  <td>{g.name}{g.companyAccountName && <div className="muted" style={{ fontSize: 12 }}>{g.companyAccountName}</div>}</td>
                  <td>{g.arrivalDate} → {g.departureDate}</td>
                  <td>{g.cutoffDate}{g.releasedAt && <div className="muted" style={{ fontSize: 12 }}>{t('libéré')}</div>}</td>
                  <td>{g.lines.map((l) => `${l.rooms} ${t(ROOM_TYPE_LABELS[l.roomType])}`).join(', ')}</td>
                  <td>{g.roomsPickedUp} / {g.roomsBlocked}</td>
                  <td>{money(g.expectedRoomRevenue)}</td>
                  <td><Badge value={g.status} /></td>
                  <td style={{ textAlign: 'end', whiteSpace: 'nowrap' }}>
                    {can('groups.manage') && g.status !== 'Cancelled' && (<>
                      <button className="btn small" onClick={() => setRooming(g)}>{t('Rooming list')}</button>{' '}
                      <button className="btn secondary small" onClick={() => setEditing(g)}>{t('Modifier')}</button>{' '}
                      {!g.releasedAt && <button className="btn secondary small" onClick={() => action(g, 'release')}>{t('Libérer')}</button>}{' '}
                      <button className="btn danger small" onClick={() => action(g, 'cancel')}>{t('Annuler')}</button>
                    </>)}
                  </td>
                </tr>
              ))}
              {items.length === 0 && <tr><td colSpan={9} className="muted">{t('Aucun groupe.')}</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
      {editing && <GroupForm group={editing === 'new' ? null : editing} onClose={() => setEditing(null)} onSaved={() => { setEditing(null); load(); }} />}
      {rooming && <RoomingList group={rooming} onClose={() => { setRooming(null); load(); }} />}
    </>
  );
}

function GroupForm({ group, onClose, onSaved }: { group: GroupDto | null; onClose: () => void; onSaved: () => void }) {
  const [companies, setCompanies] = useState<AccountDto[]>([]);
  const arrival = dayjs().add(30, 'day');
  const [f, setF] = useState({
    code: group?.code ?? '', name: group?.name ?? '', companyAccountId: group?.companyAccountId ?? '',
    contactName: group?.contactName ?? '', contactEmail: group?.contactEmail ?? '', contactPhone: group?.contactPhone ?? '',
    arrivalDate: group?.arrivalDate ?? arrival.format('YYYY-MM-DD'), departureDate: group?.departureDate ?? arrival.add(3, 'day').format('YYYY-MM-DD'),
    cutoffDate: group?.cutoffDate ?? arrival.subtract(14, 'day').format('YYYY-MM-DD'), status: group?.status ?? 'Tentative' as GroupStatus,
    mealPlan: group?.mealPlan ?? 'BedAndBreakfast' as MealPlan, roomsBilledToAccount: group?.roomsBilledToAccount ?? false, notes: group?.notes ?? '',
  });
  const [lines, setLines] = useState<{ roomType: RoomType; rooms: number; ratePerNight: number }[]>(
    group?.lines.map((l) => ({ roomType: l.roomType, rooms: l.rooms, ratePerNight: l.ratePerNight })) ?? [{ roomType: 'Double', rooms: 5, ratePerNight: 0 }]);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  useEffect(() => { api.get<AccountDto[]>('/accounts').then((r) => setCompanies(r.data)).catch(() => {}); }, []);
  const set = <K extends keyof typeof f>(k: K, v: (typeof f)[K]) => setF((s) => ({ ...s, [k]: v }));

  async function submit(e: FormEvent) {
    e.preventDefault(); setBusy(true); setError('');
    const body = {
      ...f, companyAccountId: f.companyAccountId || null, contactName: f.contactName || null, contactEmail: f.contactEmail || null,
      contactPhone: f.contactPhone || null, notes: f.notes || null, lines,
      roomsBilledToAccount: f.roomsBilledToAccount && !!f.companyAccountId,
    };
    try {
      if (group) await api.put(`/groups/${group.id}`, body); else await api.post('/groups', body);
      onSaved();
    } catch (err) { setError(apiError(err)); } finally { setBusy(false); }
  }

  return (
    <Modal title={group ? `${group.code} — ${group.name}` : t('Nouveau groupe')} onClose={onClose} wide>
      <form onSubmit={submit}>
        <div className="grid cols-3">
          <div><label>{t('Code')}</label><input value={f.code} onChange={(e) => set('code', e.target.value.toUpperCase())} required /></div>
          <div><label>{t('Nom du groupe / évènement')}</label><input value={f.name} onChange={(e) => set('name', e.target.value)} required /></div>
          <div><label>{t('Statut')}</label>
            <select value={f.status} onChange={(e) => set('status', e.target.value as GroupStatus)}>
              <option value="Tentative">{t('Option')}</option><option value="Definite">{t('Confirmé')}</option>
            </select></div>
          <div><label>{t('Arrivée')}</label><input type="date" value={f.arrivalDate} onChange={(e) => set('arrivalDate', e.target.value)} /></div>
          <div><label>{t('Départ')}</label><input type="date" value={f.departureDate} onChange={(e) => set('departureDate', e.target.value)} /></div>
          <div><label>{t('Date limite (libération auto)')}</label><input type="date" value={f.cutoffDate} onChange={(e) => set('cutoffDate', e.target.value)} /></div>
          <div><label>{t('Compte payeur')}</label>
            <select value={f.companyAccountId} onChange={(e) => set('companyAccountId', e.target.value)}>
              <option value="">—</option>{companies.map((c) => <option key={c.id} value={c.id}>{c.code} — {c.name}</option>)}
            </select></div>
          <div><label>{t('Pension')}</label>
            <select value={f.mealPlan} onChange={(e) => set('mealPlan', e.target.value as MealPlan)}>{MEALS.map((m) => <option key={m} value={m}>{t(MEAL_PLAN_LABELS[m])}</option>)}</select></div>
          <div><label>{t('Contact')}</label><input value={f.contactName} onChange={(e) => set('contactName', e.target.value)} /></div>
          <div><label>{t('E-mail du contact')}</label><input value={f.contactEmail} onChange={(e) => set('contactEmail', e.target.value)} /></div>
          <div><label>{t('Téléphone du contact')}</label><input value={f.contactPhone} onChange={(e) => set('contactPhone', e.target.value)} /></div>
        </div>
        <label className="check"><input type="checkbox" checked={f.roomsBilledToAccount} disabled={!f.companyAccountId}
          onChange={(e) => set('roomsBilledToAccount', e.target.checked)} />{t('Hébergement facturé au compte (extras à la charge des participants)')}</label>

        <h3 style={{ marginBottom: 6 }}>{t('Chambres bloquées')}</h3>
        {lines.map((l, i) => (
          <div className="row" key={i} style={{ marginBottom: 6, alignItems: 'end' }}>
            <div><label>{t('Type')}</label>
              <select value={l.roomType} onChange={(e) => setLines(lines.map((x, j) => j === i ? { ...x, roomType: e.target.value as RoomType } : x))}>
                {ROOM_TYPES.map((rt) => <option key={rt} value={rt}>{t(ROOM_TYPE_LABELS[rt])}</option>)}
              </select></div>
            <div><label>{t('Chambres')}</label><input type="number" min={1} value={l.rooms} onChange={(e) => setLines(lines.map((x, j) => j === i ? { ...x, rooms: +e.target.value } : x))} /></div>
            <div><label>{t('Tarif groupe / nuit')}</label><input type="number" min={0} value={l.ratePerNight} onChange={(e) => setLines(lines.map((x, j) => j === i ? { ...x, ratePerNight: +e.target.value } : x))} /></div>
            <div style={{ flex: '0 0 auto' }}><button type="button" className="btn danger small" onClick={() => setLines(lines.filter((_, j) => j !== i))}>×</button></div>
          </div>
        ))}
        <button type="button" className="btn secondary small" onClick={() => setLines([...lines, { roomType: 'Single', rooms: 1, ratePerNight: 0 }])}>+ {t('Ligne')}</button>
        <label>{t('Notes')}</label><input value={f.notes} onChange={(e) => set('notes', e.target.value)} />
        {error && <div className="error">{error}</div>}
        <div style={{ marginTop: 18, display: 'flex', gap: 10, justifyContent: 'flex-end' }}>
          <button type="button" className="btn secondary" onClick={onClose}>{t('Annuler')}</button>
          <button className="btn" disabled={busy}>{busy ? '…' : t('Enregistrer')}</button>
        </div>
      </form>
    </Modal>
  );
}

function RoomingList({ group, onClose }: { group: GroupDto; onClose: () => void }) {
  const [text, setText] = useState('');
  const [results, setResults] = useState<RoomingLineResult[] | null>(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const defaultType = group.lines[0]?.roomType ?? 'Double';

  function parse() {
    return text.split(/\r?\n/).map((l) => l.trim()).filter(Boolean).map((line) => {
      const [firstName, lastName, type, adults, children, email, phone, nationality] = line.split(/[;\t]/).map((x) => x?.trim());
      const roomType = (ROOM_TYPES.find((r) => r.toLowerCase() === (type ?? '').toLowerCase()) ?? defaultType) as RoomType;
      return {
        firstName: firstName ?? '', lastName: lastName ?? '', roomType, adults: Number(adults) || 1, children: Number(children) || 0,
        email: email || null, phone: phone || null, nationality: nationality || null,
      };
    });
  }

  async function submit() {
    const entries = parse();
    if (entries.length === 0) return;
    setBusy(true); setError('');
    try {
      const res = await api.post<{ lines: RoomingLineResult[] }>(`/groups/${group.id}/rooming-list`, entries);
      setResults(res.data.lines);
      if (res.data.lines.every((l) => l.success)) setText('');
    } catch (e) { setError(apiError(e)); } finally { setBusy(false); }
  }

  return (
    <Modal title={`${t('Rooming list')} — ${group.name}`} onClose={onClose} wide>
      <div className="muted" style={{ fontSize: 13 }}>
        {t('Une personne par ligne : Prénom ; Nom ; Type de chambre ; Adultes ; Enfants ; E-mail ; Téléphone ; Nationalité. Copier-coller depuis Excel accepté.')}
      </div>
      <div className="notice">
        {group.lines.map((l) => `${t(ROOM_TYPE_LABELS[l.roomType])} : ${l.pickedUp}/${l.rooms} ${t('attribuées')}`).join(' · ')}
      </div>
      <textarea rows={8} value={text} onChange={(e) => setText(e.target.value)} placeholder={'Karim;Benali;Double;2;0;karim@example.com\nSara;Haddad;Single;1'} />
      {results && (
        <div style={{ marginTop: 12 }}>
          {results.map((r, i) => (
            <div key={i} className="kv">
              <span>{r.guestName}</span>
              <span style={{ color: r.success ? 'var(--green)' : 'var(--red)' }}>{r.success ? `${t('Ch.')} ${r.roomNumber}` : r.error}</span>
            </div>
          ))}
        </div>
      )}
      {error && <div className="error">{error}</div>}
      <div style={{ marginTop: 18, display: 'flex', gap: 10, justifyContent: 'flex-end' }}>
        <button className="btn secondary" onClick={onClose}>{t('Fermer')}</button>
        <button className="btn" disabled={busy || !text.trim()} onClick={submit}>{busy ? '…' : t('Créer les réservations')}</button>
      </div>
    </Modal>
  );
}
