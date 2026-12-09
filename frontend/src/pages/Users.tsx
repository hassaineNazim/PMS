import { useEffect, useState, type FormEvent } from 'react';
import dayjs from 'dayjs';
import { api, apiError } from '../api/client';
import type { UserAccountDto, UserRole, PermissionMatrixDto } from '../api/types';
import { ROLE_LABELS } from '../api/types';
import { PageHeader, Modal, Badge } from '../components/ui';
import { useAuth } from '../auth/AuthContext';
import { t } from '../i18n';

const ROLES: UserRole[] = ['Admin', 'Manager', 'Receptionist', 'Housekeeping', 'NightAuditor', 'Accountant', 'RevenueManager', 'FoodAndBeverage'];

export const PERMISSION_LABELS: Record<string, string> = {
  'dashboard.view': 'Tableau de bord',
  'reservations.view': 'Voir les réservations',
  'reservations.manage': 'Créer / modifier / annuler les réservations',
  'reservations.waive_fees': 'Offrir les frais d’annulation / no-show',
  'rates.override': 'Passer outre les restrictions tarifaires',
  'frontdesk.checkin': 'Check-in / check-out',
  'guests.view': 'Voir les clients',
  'guests.manage': 'Créer / modifier les clients',
  'guests.delete': 'Supprimer les clients',
  'folios.view': 'Voir les folios',
  'folios.manage': 'Gérer les folios (séparation, transferts)',
  'charges.post': 'Poster des prestations',
  'charges.void': 'Annuler des prestations',
  'payments.post': 'Encaisser',
  'payments.void': 'Annuler des encaissements',
  'cash.use': 'Caisse',
  'invoices.view': 'Voir les factures',
  'invoices.manage': 'Modifier le statut des factures',
  'rooms.view': 'Voir les chambres',
  'rooms.manage': 'Créer / modifier les chambres',
  'rooms.status': 'Changer le statut des chambres',
  'housekeeping.view': 'Voir le housekeeping',
  'housekeeping.manage': 'Gérer le housekeeping',
  'rates.view': 'Voir les tarifs',
  'rates.manage': 'Gérer tarifs, plans et restrictions',
  'groups.view': 'Voir les groupes',
  'groups.manage': 'Gérer les groupes',
  'accounts.view': 'Voir les comptes sociétés / agences',
  'accounts.manage': 'Gérer les comptes sociétés / agences',
  'receivables.manage': 'Débiteurs : transferts, règlements, relances',
  'nightaudit.view': 'Voir l’audit de nuit',
  'nightaudit.run': 'Lancer l’audit de nuit',
  'channels.manage': 'Channel manager',
  'reports.view': 'Rapports',
  'reports.finance': 'Rapports financiers et exports',
  'staff.manage': 'Personnel',
  'users.manage': 'Utilisateurs et droits',
  'settings.manage': 'Paramètres de l’établissement',
  'audit.view': 'Journal d’audit',
};

export default function Users() {
  const [tab, setTab] = useState<'users' | 'roles'>('users');
  return (
    <>
      <PageHeader title={t('Utilisateurs & droits')} />
      <div className="content">
        <div className="tabs">
          <button className={tab === 'users' ? 'active' : ''} onClick={() => setTab('users')}>{t('Utilisateurs')}</button>
          <button className={tab === 'roles' ? 'active' : ''} onClick={() => setTab('roles')}>{t('Droits par rôle')}</button>
        </div>
        {tab === 'users' ? <UserList /> : <RoleMatrix />}
      </div>
    </>
  );
}

function UserList() {
  const { user } = useAuth();
  const [items, setItems] = useState<UserAccountDto[]>([]);
  const [editing, setEditing] = useState<UserAccountDto | 'new' | null>(null);
  const [resetFor, setResetFor] = useState<UserAccountDto | null>(null);
  const [error, setError] = useState('');

  function load() { api.get<UserAccountDto[]>('/admin/users').then((r) => setItems(r.data)).catch((e) => setError(apiError(e))); }
  useEffect(load, []);

  return (
    <>
      <div className="toolbar">
        <div className="muted">{t('Chaque personne a son propre compte : toutes les actions sont tracées à son nom.')}</div>
        <button className="btn" onClick={() => setEditing('new')}>+ {t('Nouvel utilisateur')}</button>
      </div>
      {error && <div className="error">{error}</div>}
      <div className="card">
        <table>
          <thead><tr><th>{t('Nom')}</th><th>{t('E-mail')}</th><th>{t('Rôle')}</th><th>{t('Dernière connexion')}</th><th>{t('Statut')}</th><th></th></tr></thead>
          <tbody>
            {items.map((u) => (
              <tr key={u.id}>
                <td>{u.fullName}{u.id === user?.id && <span className="cell-info">{t('vous')}</span>}</td>
                <td>{u.email}</td>
                <td>{t(ROLE_LABELS[u.role])}</td>
                <td>{u.lastLoginAt ? dayjs(u.lastLoginAt).format('YYYY-MM-DD HH:mm') : '—'}</td>
                <td><Badge value={u.isActive ? 'Active' : 'Inactive'} /></td>
                <td style={{ textAlign: 'end', whiteSpace: 'nowrap' }}>
                  <button className="btn secondary small" onClick={() => setEditing(u)}>{t('Modifier')}</button>{' '}
                  <button className="btn secondary small" onClick={() => setResetFor(u)}>{t('Mot de passe')}</button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {editing && <UserForm account={editing === 'new' ? null : editing} onClose={() => setEditing(null)} onSaved={() => { setEditing(null); load(); }} />}
      {resetFor && <ResetPassword account={resetFor} onClose={() => setResetFor(null)} />}
    </>
  );
}

const PASSWORD_HINT = 'Au moins 10 caractères avec une majuscule, une minuscule et un chiffre.';

function UserForm({ account, onClose, onSaved }: { account: UserAccountDto | null; onClose: () => void; onSaved: () => void }) {
  const [f, setF] = useState({ email: account?.email ?? '', fullName: account?.fullName ?? '', role: account?.role ?? 'Receptionist' as UserRole, password: '', isActive: account?.isActive ?? true });
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault(); setBusy(true); setError('');
    try {
      if (account) await api.put(`/admin/users/${account.id}`, { fullName: f.fullName, role: f.role, isActive: f.isActive });
      else await api.post('/admin/users', { email: f.email, fullName: f.fullName, role: f.role, password: f.password });
      onSaved();
    } catch (err) { setError(apiError(err)); } finally { setBusy(false); }
  }

  return (
    <Modal title={account ? account.fullName : t('Nouvel utilisateur')} onClose={onClose}>
      <form onSubmit={submit}>
        <label>{t('Nom complet')}</label><input value={f.fullName} onChange={(e) => setF({ ...f, fullName: e.target.value })} required />
        {!account && (<><label>{t('E-mail (identifiant)')}</label><input type="email" value={f.email} onChange={(e) => setF({ ...f, email: e.target.value })} required /></>)}
        <label>{t('Rôle')}</label>
        <select value={f.role} onChange={(e) => setF({ ...f, role: e.target.value as UserRole })}>{ROLES.map((r) => <option key={r} value={r}>{t(ROLE_LABELS[r])}</option>)}</select>
        {!account && (<>
          <label>{t('Mot de passe initial')}</label>
          <input type="password" autoComplete="new-password" value={f.password} onChange={(e) => setF({ ...f, password: e.target.value })} required />
          <div className="muted" style={{ fontSize: 12, marginTop: 4 }}>{t(PASSWORD_HINT)}</div>
        </>)}
        {account && <label className="check"><input type="checkbox" checked={f.isActive} onChange={(e) => setF({ ...f, isActive: e.target.checked })} />{t('Compte actif')}</label>}
        {error && <div className="error">{error}</div>}
        <div style={{ marginTop: 18, display: 'flex', gap: 10, justifyContent: 'flex-end' }}>
          <button type="button" className="btn secondary" onClick={onClose}>{t('Annuler')}</button>
          <button className="btn" disabled={busy}>{busy ? '…' : t('Enregistrer')}</button>
        </div>
      </form>
    </Modal>
  );
}

function ResetPassword({ account, onClose }: { account: UserAccountDto; onClose: () => void }) {
  const [password, setPassword] = useState('');
  const [error, setError] = useState('');
  const [done, setDone] = useState(false);
  async function submit(e: FormEvent) {
    e.preventDefault(); setError('');
    try { await api.post(`/admin/users/${account.id}/password`, { newPassword: password }); setDone(true); }
    catch (err) { setError(apiError(err)); }
  }
  return (
    <Modal title={`${t('Nouveau mot de passe')} — ${account.fullName}`} onClose={onClose}>
      {done ? (
        <><div className="notice">{t('Mot de passe modifié. Communiquez-le à la personne de vive voix.')}</div>
          <div style={{ textAlign: 'end', marginTop: 12 }}><button className="btn" onClick={onClose}>{t('Fermer')}</button></div></>
      ) : (
        <form onSubmit={submit}>
          <input type="password" autoComplete="new-password" value={password} onChange={(e) => setPassword(e.target.value)} required />
          <div className="muted" style={{ fontSize: 12, marginTop: 4 }}>{t(PASSWORD_HINT)}</div>
          {error && <div className="error">{error}</div>}
          <div style={{ marginTop: 18, display: 'flex', gap: 10, justifyContent: 'flex-end' }}>
            <button type="button" className="btn secondary" onClick={onClose}>{t('Annuler')}</button>
            <button className="btn">{t('Enregistrer')}</button>
          </div>
        </form>
      )}
    </Modal>
  );
}

function RoleMatrix() {
  const { refresh } = useAuth();
  const [matrix, setMatrix] = useState<PermissionMatrixDto | null>(null);
  const [draft, setDraft] = useState<Record<string, Set<string>>>({});
  const [error, setError] = useState('');
  const [info, setInfo] = useState('');

  function load() {
    api.get<PermissionMatrixDto>('/admin/roles').then((r) => {
      setMatrix(r.data);
      setDraft(Object.fromEntries(r.data.roles.map((x) => [x.role, new Set(x.permissions)])));
    }).catch((e) => setError(apiError(e)));
  }
  useEffect(load, []);

  function toggle(role: string, perm: string) {
    setDraft((d) => {
      const next = new Set(d[role]);
      if (next.has(perm)) next.delete(perm); else next.add(perm);
      return { ...d, [role]: next };
    });
  }
  const changed = (role: string) => {
    const original = matrix?.roles.find((r) => r.role === role);
    if (!original) return false;
    const now = draft[role];
    return original.permissions.length !== now.size || original.permissions.some((p) => !now.has(p));
  };
  async function save(role: UserRole) {
    setError(''); setInfo('');
    try { await api.put(`/admin/roles/${role}`, { permissions: [...draft[role]] }); setInfo(t('Droits du rôle « {r} » enregistrés.', { r: t(ROLE_LABELS[role]) })); load(); await refresh(); }
    catch (e) { setError(apiError(e)); }
  }
  async function reset(role: UserRole) {
    if (!confirm(t('Revenir aux droits par défaut pour « {r} » ?', { r: t(ROLE_LABELS[role]) }))) return;
    try { await api.delete(`/admin/roles/${role}`); load(); await refresh(); } catch (e) { setError(apiError(e)); }
  }

  if (!matrix) return error ? <div className="error">{error}</div> : <div>{t('Chargement…')}</div>;
  return (
    <>
      {error && <div className="notice danger">{error}</div>}
      {info && <div className="notice">{info}</div>}
      <div className="muted" style={{ marginBottom: 10, fontSize: 13 }}>{t('L’administrateur a toujours tous les droits. Les modifications s’appliquent à la prochaine action des utilisateurs concernés.')}</div>
      <div className="card scroll-x">
        <table className="matrix">
          <thead>
            <tr>
              <th>{t('Permission')}</th>
              {matrix.roles.map((r) => <th key={r.role}>{t(ROLE_LABELS[r.role])}{r.isCustomized && <div className="cell-info">{t('personnalisé')}</div>}</th>)}
            </tr>
          </thead>
          <tbody>
            {matrix.allPermissions.map((p) => (
              <tr key={p}>
                <td title={p}>{t(PERMISSION_LABELS[p] ?? p)}</td>
                {matrix.roles.map((r) => (
                  <td key={r.role}><input type="checkbox" disabled={r.locked} checked={draft[r.role]?.has(p) ?? false} onChange={() => toggle(r.role, p)} /></td>
                ))}
              </tr>
            ))}
            <tr>
              <td></td>
              {matrix.roles.map((r) => (
                <td key={r.role} style={{ whiteSpace: 'nowrap' }}>
                  {!r.locked && <button className="btn small" disabled={!changed(r.role)} onClick={() => save(r.role)}>{t('Enregistrer')}</button>}
                  {!r.locked && r.isCustomized && <div style={{ marginTop: 4 }}><button className="btn secondary small" onClick={() => reset(r.role)}>{t('Défaut')}</button></div>}
                </td>
              ))}
            </tr>
          </tbody>
        </table>
      </div>
    </>
  );
}
