import { useEffect, useState, type FormEvent } from 'react';
import dayjs from 'dayjs';
import { api, apiError } from '../api/client';
import type { AccountDto, AccountType, AgingRowDto, StatementDto, CommissionRowDto, PaymentMethod, ReceivableDto } from '../api/types';
import { ACCOUNT_TYPE_LABELS, PAYMENT_METHOD_LABELS } from '../api/types';
import { PageHeader, Modal, Badge, money, saveBlob } from '../components/ui';
import { useAuth } from '../auth/AuthContext';
import { t, getLang } from '../i18n';

type Tab = 'accounts' | 'aging' | 'commissions';
const TYPES: AccountType[] = ['Company', 'TravelAgency', 'TourOperator'];

export default function Accounts() {
  const { can } = useAuth();
  const [tab, setTab] = useState<Tab>('accounts');
  return (
    <>
      <PageHeader title={t('Comptes & débiteurs')} />
      <div className="content">
        <div className="tabs">
          <button className={tab === 'accounts' ? 'active' : ''} onClick={() => setTab('accounts')}>{t('Sociétés & agences')}</button>
          <button className={tab === 'aging' ? 'active' : ''} onClick={() => setTab('aging')}>{t('Balance âgée')}</button>
          {can('reports.finance') && <button className={tab === 'commissions' ? 'active' : ''} onClick={() => setTab('commissions')}>{t('Commissions')}</button>}
        </div>
        {tab === 'accounts' && <AccountList />}
        {tab === 'aging' && <Aging />}
        {tab === 'commissions' && <Commissions />}
      </div>
    </>
  );
}

function AccountList() {
  const { can } = useAuth();
  const [items, setItems] = useState<AccountDto[]>([]);
  const [editing, setEditing] = useState<AccountDto | 'new' | null>(null);
  const [statementFor, setStatementFor] = useState<string | null>(null);
  const [error, setError] = useState('');

  function load() { api.get<AccountDto[]>('/accounts').then((r) => setItems(r.data)).catch((e) => setError(apiError(e))); }
  useEffect(load, []);

  return (
    <>
      <div className="toolbar">
        <div className="muted">{t('Facturation différée (débiteurs), plafonds de crédit et commissions d’agence.')}</div>
        {can('accounts.manage') && <button className="btn" onClick={() => setEditing('new')}>+ {t('Nouveau compte')}</button>}
      </div>
      {error && <div className="error">{error}</div>}
      <div className="card scroll-x">
        <table>
          <thead><tr><th>{t('Code')}</th><th>{t('Nom')}</th><th>{t('Type')}</th><th>{t('Débiteur')}</th><th>{t('Échéance')}</th><th>{t('Plafond')}</th><th>{t('Commission')}</th><th>{t('Encours')}</th><th></th></tr></thead>
          <tbody>
            {items.map((a) => (
              <tr key={a.id} style={{ opacity: a.isActive ? 1 : 0.5 }}>
                <td><strong>{a.code}</strong></td><td>{a.name}</td><td>{t(ACCOUNT_TYPE_LABELS[a.type])}</td>
                <td>{a.allowDirectBilling ? t('Oui') : t('Non')}</td>
                <td>{t('{n} jours', { n: a.paymentTermsDays })}</td>
                <td>{a.creditLimit ? money(a.creditLimit) : '—'}</td>
                <td>{a.commissionPercent ? `${a.commissionPercent} %` : '—'}</td>
                <td style={{ color: a.creditLimit && a.openBalance > a.creditLimit ? 'var(--red)' : undefined }}>{money(a.openBalance)}</td>
                <td style={{ textAlign: 'end', whiteSpace: 'nowrap' }}>
                  <button className="btn secondary small" onClick={() => setStatementFor(a.id)}>{t('Relevé')}</button>{' '}
                  {can('accounts.manage') && <button className="btn secondary small" onClick={() => setEditing(a)}>{t('Modifier')}</button>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {editing && <AccountForm account={editing === 'new' ? null : editing} onClose={() => setEditing(null)} onSaved={() => { setEditing(null); load(); }} />}
      {statementFor && <Statement accountId={statementFor} onClose={() => { setStatementFor(null); load(); }} />}
    </>
  );
}

function AccountForm({ account, onClose, onSaved }: { account: AccountDto | null; onClose: () => void; onSaved: () => void }) {
  const [f, setF] = useState({
    code: account?.code ?? '', name: account?.name ?? '', type: account?.type ?? 'Company' as AccountType,
    contactName: account?.contactName ?? '', email: account?.email ?? '', phone: account?.phone ?? '',
    address: account?.address ?? '', city: account?.city ?? '', country: account?.country ?? '',
    taxId: account?.taxId ?? '', statId: account?.statId ?? '', tradeRegister: account?.tradeRegister ?? '', taxArticle: account?.taxArticle ?? '',
    allowDirectBilling: account?.allowDirectBilling ?? true, creditLimit: account?.creditLimit ?? 0,
    paymentTermsDays: account?.paymentTermsDays ?? 30, commissionPercent: account?.commissionPercent ?? 0,
    isActive: account?.isActive ?? true, notes: account?.notes ?? '',
  });
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const set = <K extends keyof typeof f>(k: K, v: (typeof f)[K]) => setF((s) => ({ ...s, [k]: v }));

  async function submit(e: FormEvent) {
    e.preventDefault(); setBusy(true); setError('');
    const body = Object.fromEntries(Object.entries(f).map(([k, v]) => [k, v === '' ? null : v]));
    try {
      if (account) await api.put(`/accounts/${account.id}`, body); else await api.post('/accounts', body);
      onSaved();
    } catch (err) { setError(apiError(err)); } finally { setBusy(false); }
  }

  const text = (k: keyof typeof f, label: string) => (
    <div><label>{t(label)}</label><input value={f[k] as string} onChange={(e) => set(k, e.target.value as never)} /></div>
  );

  return (
    <Modal title={account ? `${account.code} — ${account.name}` : t('Nouveau compte')} onClose={onClose} wide>
      <form onSubmit={submit}>
        <div className="grid cols-3">
          <div><label>{t('Code')}</label><input value={f.code} onChange={(e) => set('code', e.target.value.toUpperCase())} required /></div>
          <div><label>{t('Raison sociale')}</label><input value={f.name} onChange={(e) => set('name', e.target.value)} required /></div>
          <div><label>{t('Type')}</label>
            <select value={f.type} onChange={(e) => set('type', e.target.value as AccountType)}>{TYPES.map((x) => <option key={x} value={x}>{t(ACCOUNT_TYPE_LABELS[x])}</option>)}</select></div>
          {text('contactName', 'Contact')}
          {text('email', 'E-mail')}
          {text('phone', 'Téléphone')}
          {text('address', 'Adresse')}
          {text('city', 'Ville')}
          {text('country', 'Pays')}
          {text('taxId', 'NIF')}
          {text('statId', 'NIS')}
          {text('tradeRegister', 'RC')}
          {text('taxArticle', 'Article d’imposition')}
          <div><label>{t('Délai de paiement (jours)')}</label><input type="number" min={0} value={f.paymentTermsDays} onChange={(e) => set('paymentTermsDays', +e.target.value)} /></div>
          <div><label>{t('Plafond de crédit (0 = aucun)')}</label><input type="number" min={0} value={f.creditLimit} onChange={(e) => set('creditLimit', +e.target.value)} /></div>
          <div><label>{t('Commission (%)')}</label><input type="number" min={0} max={100} step="0.5" value={f.commissionPercent} onChange={(e) => set('commissionPercent', +e.target.value)} /></div>
        </div>
        <label>{t('Notes')}</label><input value={f.notes} onChange={(e) => set('notes', e.target.value)} />
        <div style={{ display: 'flex', gap: 22 }}>
          <label className="check"><input type="checkbox" checked={f.allowDirectBilling} onChange={(e) => set('allowDirectBilling', e.target.checked)} />{t('Autoriser la facturation différée (débiteur)')}</label>
          <label className="check"><input type="checkbox" checked={f.isActive} onChange={(e) => set('isActive', e.target.checked)} />{t('Actif')}</label>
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

const METHODS: PaymentMethod[] = ['BankTransfer', 'Cheque', 'Cash', 'CIB', 'Edahabia', 'Other'];

function Statement({ accountId, onClose }: { accountId: string; onClose: () => void }) {
  const { can } = useAuth();
  const [s, setS] = useState<StatementDto | null>(null);
  const [paying, setPaying] = useState<ReceivableDto | null>(null);
  const [amount, setAmount] = useState(0);
  const [method, setMethod] = useState<PaymentMethod>('BankTransfer');
  const [reference, setReference] = useState('');
  const [error, setError] = useState('');
  const [info, setInfo] = useState('');

  function load() { api.get<StatementDto>(`/accounts/${accountId}/statement`).then((r) => setS(r.data)).catch((e) => setError(apiError(e))); }
  useEffect(load, [accountId]);

  async function pay() {
    if (!paying) return;
    setError('');
    try {
      await api.post(`/accounts/${accountId}/payments`, { invoiceId: paying.invoiceId, amount, method, reference: reference || null });
      setPaying(null); setReference(''); load();
    } catch (e) { setError(apiError(e)); }
  }
  async function remind() {
    setError(''); setInfo('');
    try {
      const res = await api.post<{ invoices: number }>(`/accounts/${accountId}/reminders`);
      setInfo(t('Relance envoyée ({n} facture(s)).', { n: res.data?.invoices ?? '' }));
      load();
    } catch (e) { setError(apiError(e)); }
  }
  async function pdf(r: ReceivableDto) {
    try {
      const res = await api.get(`/invoices/${r.invoiceId}/pdf`, { params: { lang: getLang() }, responseType: 'blob' });
      saveBlob(res.data, `${r.number}.pdf`);
    } catch (e) { setError(apiError(e)); }
  }

  return (
    <Modal title={s ? `${t('Relevé')} — ${s.account.name}` : t('Relevé')} onClose={onClose} wide>
      {error && <div className="notice danger">{error}</div>}
      {info && <div className="notice">{info}</div>}
      {!s ? <div>{t('Chargement…')}</div> : (
        <>
          <AgingCells a={s.aging} currency={s.currency} />
          <div className="scroll-x" style={{ marginTop: 12 }}>
            <table>
              <thead><tr><th>{t('Facture')}</th><th>{t('Émise')}</th><th>{t('Échéance')}</th><th>{t('Client')}</th><th>{t('Total')}</th><th>{t('Payé')}</th><th>{t('Solde')}</th><th>{t('Retard')}</th><th>{t('Relances')}</th><th></th></tr></thead>
              <tbody>
                {s.invoices.map((r) => (
                  <tr key={r.invoiceId}>
                    <td>{r.number} <Badge value={r.status} /></td><td>{r.issuedOn}</td><td>{r.dueDate ?? '—'}</td>
                    <td>{r.guestName}{r.roomNumber ? ` (${r.roomNumber})` : ''}</td>
                    <td>{money(r.total, s.currency)}</td><td>{money(r.paid, s.currency)}</td>
                    <td style={{ color: r.balance > 0 ? 'var(--red)' : 'var(--green)' }}>{money(r.balance, s.currency)}</td>
                    <td>{r.daysOverdue > 0 ? t('{n} j', { n: r.daysOverdue }) : '—'}</td>
                    <td>{r.reminderCount}{r.lastReminderAt ? ` (${dayjs(r.lastReminderAt).format('DD/MM')})` : ''}</td>
                    <td style={{ whiteSpace: 'nowrap', textAlign: 'end' }}>
                      <button className="btn secondary small" onClick={() => pdf(r)}>PDF</button>{' '}
                      {r.balance > 0 && can('receivables.manage') && <button className="btn small" onClick={() => { setPaying(r); setAmount(r.balance); }}>{t('Règlement')}</button>}
                    </td>
                  </tr>
                ))}
                {s.invoices.length === 0 && <tr><td colSpan={10} className="muted">{t('Aucune facture sur ce compte.')}</td></tr>}
              </tbody>
            </table>
          </div>
          {paying && (
            <div className="card" style={{ marginTop: 12 }}>
              <strong>{t('Règlement de la facture {n}', { n: paying.number })}</strong>
              <div className="row">
                <div><label>{t('Montant')}</label><input type="number" min={0} value={amount} onChange={(e) => setAmount(+e.target.value)} /></div>
                <div><label>{t('Mode')}</label><select value={method} onChange={(e) => setMethod(e.target.value as PaymentMethod)}>{METHODS.map((m) => <option key={m} value={m}>{t(PAYMENT_METHOD_LABELS[m])}</option>)}</select></div>
                <div><label>{t('Référence (virement, chèque…)')}</label><input value={reference} onChange={(e) => setReference(e.target.value)} /></div>
              </div>
              <div style={{ display: 'flex', gap: 8, marginTop: 10 }}>
                <button className="btn small" onClick={pay}>{t('Enregistrer le règlement')}</button>
                <button className="btn secondary small" onClick={() => setPaying(null)}>{t('Annuler')}</button>
              </div>
            </div>
          )}
          <div style={{ marginTop: 18, display: 'flex', gap: 10, justifyContent: 'space-between' }}>
            {can('receivables.manage') && s.aging.total - s.aging.current > 0
              ? <button className="btn secondary" onClick={remind}>{t('Envoyer une relance par e-mail')}</button> : <span />}
            <button className="btn" onClick={onClose}>{t('Fermer')}</button>
          </div>
        </>
      )}
    </Modal>
  );
}

function AgingCells({ a, currency }: { a: { current: number; days1To30: number; days31To60: number; days61To90: number; over90: number; total: number }; currency?: string }) {
  const cells: [string, number][] = [
    ['Non échu', a.current], ['1–30 j', a.days1To30], ['31–60 j', a.days31To60], ['61–90 j', a.days61To90], ['> 90 j', a.over90], ['Total', a.total],
  ];
  return (
    <div className="grid" style={{ gridTemplateColumns: 'repeat(6, 1fr)' }}>
      {cells.map(([k, v], i) => (
        <div key={k} className="card stat" style={{ padding: 10 }}>
          <div className="label">{t(k)}</div>
          <div style={{ fontWeight: 700, color: i >= 2 && i <= 4 && v > 0 ? 'var(--red)' : undefined }}>{money(v, currency)}</div>
        </div>
      ))}
    </div>
  );
}

function Aging() {
  const [rows, setRows] = useState<AgingRowDto[]>([]);
  const [error, setError] = useState('');
  const [statementFor, setStatementFor] = useState<string | null>(null);
  function load() { api.get<AgingRowDto[]>('/accounts/aging').then((r) => setRows(r.data)).catch((e) => setError(apiError(e))); }
  useEffect(load, []);
  const sum = rows.reduce((s, r) => ({
    current: s.current + r.aging.current, days1To30: s.days1To30 + r.aging.days1To30, days31To60: s.days31To60 + r.aging.days31To60,
    days61To90: s.days61To90 + r.aging.days61To90, over90: s.over90 + r.aging.over90, total: s.total + r.aging.total,
  }), { current: 0, days1To30: 0, days31To60: 0, days61To90: 0, over90: 0, total: 0 });

  return (
    <>
      {error && <div className="error">{error}</div>}
      <AgingCells a={sum} />
      <div className="card scroll-x" style={{ marginTop: 14 }}>
        <table>
          <thead><tr><th>{t('Compte')}</th><th>{t('Non échu')}</th><th>1–30 j</th><th>31–60 j</th><th>61–90 j</th><th>&gt; 90 j</th><th>{t('Total')}</th><th>{t('Plafond')}</th><th></th></tr></thead>
          <tbody>
            {rows.map((r) => (
              <tr key={r.accountId}>
                <td><strong>{r.code}</strong> {r.name}</td>
                <td>{money(r.aging.current)}</td><td>{money(r.aging.days1To30)}</td><td>{money(r.aging.days31To60)}</td>
                <td>{money(r.aging.days61To90)}</td><td>{money(r.aging.over90)}</td>
                <td style={{ fontWeight: 700, color: r.creditLimit && r.aging.total > r.creditLimit ? 'var(--red)' : undefined }}>{money(r.aging.total)}</td>
                <td>{r.creditLimit ? money(r.creditLimit) : '—'}</td>
                <td style={{ textAlign: 'end' }}><button className="btn secondary small" onClick={() => setStatementFor(r.accountId)}>{t('Relevé')}</button></td>
              </tr>
            ))}
            {rows.length === 0 && <tr><td colSpan={9} className="muted">{t('Aucune créance en cours.')}</td></tr>}
          </tbody>
        </table>
      </div>
      {statementFor && <Statement accountId={statementFor} onClose={() => { setStatementFor(null); load(); }} />}
    </>
  );
}

function Commissions() {
  const [from, setFrom] = useState(dayjs().startOf('month').format('YYYY-MM-DD'));
  const [to, setTo] = useState(dayjs().endOf('month').format('YYYY-MM-DD'));
  const [rows, setRows] = useState<CommissionRowDto[]>([]);
  const [error, setError] = useState('');
  useEffect(() => {
    api.get<CommissionRowDto[]>('/accounts/commissions', { params: { from, to } }).then((r) => setRows(r.data)).catch((e) => setError(apiError(e)));
  }, [from, to]);
  const total = rows.reduce((s, r) => s + r.commission, 0);
  return (
    <>
      <div className="toolbar">
        <div className="row" style={{ maxWidth: 420 }}>
          <div><label>{t('Départs du')}</label><input type="date" value={from} onChange={(e) => setFrom(e.target.value)} /></div>
          <div><label>{t('au')}</label><input type="date" value={to} onChange={(e) => setTo(e.target.value)} /></div>
        </div>
        <div className="stat"><div className="label">{t('Total des commissions')}</div><div className="value">{money(total)}</div></div>
      </div>
      {error && <div className="error">{error}</div>}
      <div className="card scroll-x">
        <table>
          <thead><tr><th>{t('Source')}</th><th>{t('Nom')}</th><th>%</th><th>{t('Séjours')}</th><th>{t('Nuitées')}</th><th>{t('CA hébergement')}</th><th>{t('Commission')}</th></tr></thead>
          <tbody>
            {rows.map((r) => (
              <tr key={r.source + r.name}>
                <td>{r.source === 'channel' ? t('Canal') : t('Agence')}</td><td>{r.name}</td><td>{r.commissionPercent} %</td>
                <td>{r.stays}</td><td>{r.roomNights}</td><td>{money(r.roomRevenue)}</td><td><strong>{money(r.commission)}</strong></td>
              </tr>
            ))}
            {rows.length === 0 && <tr><td colSpan={7} className="muted">{t('Aucune commission sur la période.')}</td></tr>}
          </tbody>
        </table>
      </div>
    </>
  );
}
