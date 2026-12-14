import { useEffect, useState, type FormEvent } from 'react';
import { api, apiError } from '../api/client';
import type { UserListItemDto, UserRole } from '../api/types';
import { PageHeader, Modal, Badge } from '../components/ui';

const ROLES: UserRole[] = ['Admin', 'Manager', 'Receptionist', 'Housekeeping'];

export default function UsersPage() {
  const [users, setUsers] = useState<UserListItemDto[]>([]);
  const [editing, setEditing] = useState<UserListItemDto | null>(null);
  const [creating, setCreating] = useState(false);
  const [error, setError] = useState('');

  function load() {
    api.get<UserListItemDto[]>('/users')
      .then((r) => setUsers(r.data))
      .catch((e) => setError(apiError(e)));
  }

  useEffect(load, []);

  async function toggleActive(u: UserListItemDto) {
    if (!confirm(`${u.isActive ? 'Désactiver' : 'Réactiver'} l'utilisateur ${u.fullName} ?`)) return;
    try {
      await api.put(`/users/${u.id}`, {
        fullName: u.fullName,
        role: u.role,
        isActive: !u.isActive,
      });
      load();
    } catch (e) {
      alert(apiError(e));
    }
  }

  return (
    <>
      <PageHeader title="Utilisateurs">
        <button className="btn" onClick={() => setCreating(true)}>+ Nouvel utilisateur</button>
      </PageHeader>
      <div className="content">
        {error && <div className="error">{error}</div>}
        <div className="card">
          <table>
            <thead>
              <tr>
                <th>Nom complet</th>
                <th>Email</th>
                <th>Rôle</th>
                <th>Statut</th>
                <th>Dernière connexion</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              {users.map((u) => (
                <tr key={u.id}>
                  <td><strong>{u.fullName}</strong></td>
                  <td>{u.email}</td>
                  <td><Badge value={u.role} /></td>
                  <td>
                    <span style={{ color: u.isActive ? 'var(--green, #2e7d32)' : 'var(--red, #d32f2f)', fontWeight: 600 }}>
                      {u.isActive ? 'Actif' : 'Inactif'}
                    </span>
                  </td>
                  <td>{u.lastLoginAt ? new Date(u.lastLoginAt).toLocaleString('fr-FR') : 'Jamais'}</td>
                  <td style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>
                    <button className="btn secondary small" onClick={() => setEditing(u)}>Modifier</button>{' '}
                    <button className={`btn small ${u.isActive ? 'danger' : 'secondary'}`} onClick={() => toggleActive(u)}>
                      {u.isActive ? 'Désactiver' : 'Activer'}
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      {creating && (
        <CreateUserModal onClose={() => setCreating(false)} onSaved={() => { setCreating(false); load(); }} />
      )}

      {editing && (
        <EditUserModal user={editing} onClose={() => setEditing(null)} onSaved={() => { setEditing(null); load(); }} />
      )}
    </>
  );
}

function CreateUserModal({ onClose, onSaved }: { onClose: () => void; onSaved: () => void }) {
  const [email, setEmail] = useState('');
  const [fullName, setFullName] = useState('');
  const [password, setPassword] = useState('');
  const [role, setRole] = useState<UserRole>('Receptionist');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError('');
    try {
      await api.post('/users', { email, fullName, password, role });
      onSaved();
    } catch (err) {
      setError(apiError(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal title="Nouvel utilisateur" onClose={onClose}>
      <form onSubmit={submit}>
        <label>Nom complet</label>
        <input value={fullName} onChange={(e) => setFullName(e.target.value)} placeholder="Ex: Jean Dupont" required />
        <label>Email de connexion</label>
        <input type="email" value={email} onChange={(e) => setEmail(e.target.value)} placeholder="jean.dupont@hotel.dz" required />
        <label>Mot de passe initial</label>
        <input type="password" value={password} onChange={(e) => setPassword(e.target.value)} minLength={6} required />
        <label>Rôle</label>
        <select value={role} onChange={(e) => setRole(e.target.value as UserRole)}>
          {ROLES.map((r) => <option key={r} value={r}>{r}</option>)}
        </select>
        {error && <div className="error">{error}</div>}
        <div style={{ marginTop: 18, display: 'flex', gap: 10, justifyContent: 'flex-end' }}>
          <button type="button" className="btn secondary" onClick={onClose}>Annuler</button>
          <button className="btn" disabled={busy}>{busy ? '…' : 'Créer'}</button>
        </div>
      </form>
    </Modal>
  );
}

function EditUserModal({ user, onClose, onSaved }: { user: UserListItemDto; onClose: () => void; onSaved: () => void }) {
  const [fullName, setFullName] = useState(user.fullName);
  const [role, setRole] = useState<UserRole>(user.role);
  const [isActive, setIsActive] = useState(user.isActive);
  const [newPassword, setNewPassword] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError('');
    try {
      await api.put(`/users/${user.id}`, {
        fullName,
        role,
        isActive,
        newPassword: newPassword || undefined,
      });
      onSaved();
    } catch (err) {
      setError(apiError(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal title={`Modifier — ${user.email}`} onClose={onClose}>
      <form onSubmit={submit}>
        <label>Nom complet</label>
        <input value={fullName} onChange={(e) => setFullName(e.target.value)} required />
        <label>Rôle</label>
        <select value={role} onChange={(e) => setRole(e.target.value as UserRole)}>
          {ROLES.map((r) => <option key={r} value={r}>{r}</option>)}
        </select>
        <label style={{ display: 'flex', alignItems: 'center', gap: 8, marginTop: 10, cursor: 'pointer' }}>
          <input type="checkbox" checked={isActive} onChange={(e) => setIsActive(e.target.checked)} style={{ width: 'auto' }} />
          <span>Compte actif</span>
        </label>
        <label style={{ marginTop: 12 }}>Nouveau mot de passe (laisser vide pour ne pas changer)</label>
        <input type="password" value={newPassword} onChange={(e) => setNewPassword(e.target.value)} minLength={6} placeholder="Optionnel" />
        {error && <div className="error">{error}</div>}
        <div style={{ marginTop: 18, display: 'flex', gap: 10, justifyContent: 'flex-end' }}>
          <button type="button" className="btn secondary" onClick={onClose}>Annuler</button>
          <button className="btn" disabled={busy}>{busy ? '…' : 'Enregistrer'}</button>
        </div>
      </form>
    </Modal>
  );
}
