import { NavLink, Outlet } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';

interface NavItem {
  to: string;
  label: string;
  end?: boolean;
  roles?: string[];
}

const allLinks: NavItem[] = [
  { to: '/', label: 'Tableau de bord', end: true, roles: ['Admin', 'Manager', 'Receptionist'] },
  { to: '/reservations', label: 'Réservations', roles: ['Admin', 'Manager', 'Receptionist'] },
  { to: '/rooms', label: 'Chambres', roles: ['Admin', 'Manager', 'Receptionist', 'Housekeeping'] },
  { to: '/housekeeping', label: 'Housekeeping', roles: ['Admin', 'Manager', 'Receptionist', 'Housekeeping'] },
  { to: '/guests', label: 'Clients', roles: ['Admin', 'Manager', 'Receptionist'] },
  { to: '/invoices', label: 'Factures', roles: ['Admin', 'Manager', 'Receptionist'] },
  { to: '/cash', label: 'Caisse', roles: ['Admin', 'Manager', 'Receptionist'] },
  { to: '/rates', label: 'Tarifs', roles: ['Admin', 'Manager'] },
  { to: '/reports', label: 'Rapports', roles: ['Admin', 'Manager', 'Receptionist'] },
  { to: '/staff', label: 'Personnel', roles: ['Admin', 'Manager'] },
  { to: '/users', label: 'Utilisateurs', roles: ['Admin', 'Manager'] },
  { to: '/settings', label: 'Paramètres', roles: ['Admin', 'Manager'] },
];

export default function Layout() {
  const { user, logout } = useAuth();
  const visibleLinks = allLinks.filter((l) => !l.roles || (user?.role && l.roles.includes(user.role)));

  return (
    <div className="layout">
      <aside className="sidebar">
        <div className="brand">🏨 PMS</div>
        <nav>
          {visibleLinks.map((l) => (
            <NavLink key={l.to} to={l.to} end={l.end}>
              {l.label}
            </NavLink>
          ))}
        </nav>
        <div className="spacer" />
        <div className="user">
          <div style={{ fontWeight: 600 }}>{user?.fullName}</div>
          <div className="muted">{user?.role}</div>
          <button className="btn secondary small" style={{ marginTop: 10 }} onClick={logout}>
            Déconnexion
          </button>
        </div>
      </aside>
      <div className="main">
        <Outlet />
      </div>
    </div>
  );
}
