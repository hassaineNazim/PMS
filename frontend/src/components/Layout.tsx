import { NavLink, Outlet } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';
import { t } from '../i18n';
import { LanguageSwitcher } from './ui';
import { ROLE_LABELS } from '../api/types';

// Each page is shown only when the user's role holds the permission the API requires for it.
const links: { to: string; label: string; end?: boolean; perm: string; section?: string }[] = [
  { to: '/', label: 'Tableau de bord', end: true, perm: 'dashboard.view' },
  { to: '/reservations', label: 'Réservations', perm: 'reservations.view', section: 'Réception' },
  { to: '/inventory', label: 'Disponibilités', perm: 'reservations.view' },
  { to: '/groups', label: 'Groupes', perm: 'groups.view' },
  { to: '/guests', label: 'Clients', perm: 'guests.view' },
  { to: '/rooms', label: 'Chambres', perm: 'rooms.view' },
  { to: '/housekeeping', label: 'Housekeeping', perm: 'housekeeping.view' },
  { to: '/invoices', label: 'Factures', perm: 'invoices.view', section: 'Finance' },
  { to: '/accounts', label: 'Comptes & débiteurs', perm: 'accounts.view' },
  { to: '/cash', label: 'Caisse', perm: 'cash.use' },
  { to: '/night-audit', label: 'Audit de nuit', perm: 'nightaudit.view' },
  { to: '/reports', label: 'Rapports', perm: 'reports.view' },
  { to: '/rates', label: 'Tarifs & restrictions', perm: 'rates.view', section: 'Distribution' },
  { to: '/channels', label: 'Channel manager', perm: 'channels.manage' },
  { to: '/staff', label: 'Personnel', perm: 'staff.manage', section: 'Administration' },
  { to: '/users', label: 'Utilisateurs & droits', perm: 'users.manage' },
  { to: '/audit', label: "Journal d'audit", perm: 'audit.view' },
  { to: '/settings', label: 'Paramètres', perm: 'settings.manage' },
];

export default function Layout() {
  const { user, logout, can } = useAuth();
  const visible = links.filter((l) => can(l.perm));
  let lastSection: string | undefined;
  return (
    <div className="layout">
      <aside className="sidebar">
        <div className="brand">🏨 {user?.tenantName ?? 'PMS'}</div>
        {user?.businessDate && (
          <div className="business-date">{t('Date hôtelière')} : <strong>{user.businessDate}</strong></div>
        )}
        <nav>
          {visible.map((l) => {
            const header = l.section && l.section !== lastSection ? l.section : null;
            if (l.section) lastSection = l.section;
            return (
              <div key={l.to}>
                {header && <div className="nav-section">{t(header)}</div>}
                <NavLink to={l.to} end={l.end}>{t(l.label)}</NavLink>
              </div>
            );
          })}
        </nav>
        <div className="spacer" />
        <div className="user">
          <div style={{ fontWeight: 600 }}>{user?.fullName}</div>
          <div className="muted">{user ? t(ROLE_LABELS[user.role] ?? user.role) : ''}</div>
          <LanguageSwitcher />
          <button className="btn secondary small" style={{ marginTop: 10 }} onClick={logout}>
            {t('Déconnexion')}
          </button>
        </div>
      </aside>
      <div className="main">
        <Outlet />
      </div>
    </div>
  );
}
