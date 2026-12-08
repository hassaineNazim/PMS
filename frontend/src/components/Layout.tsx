import { NavLink, Outlet } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';

// Mirrors the backend [Authorize(Roles = …)] rules so users only see pages they can use.
const FRONT_DESK = ['Admin', 'Manager', 'Receptionist'];
const MANAGEMENT = ['Admin', 'Manager'];
const HOUSEKEEPING = ['Admin', 'Manager', 'Housekeeping'];

const links: { to: string; label: string; end?: boolean; roles?: string[] }[] = [
  { to: '/', label: 'Tableau de bord', end: true },
  { to: '/reservations', label: 'Réservations', roles: FRONT_DESK },
  { to: '/rooms', label: 'Chambres' },
  { to: '/housekeeping', label: 'Housekeeping', roles: HOUSEKEEPING },
  { to: '/guests', label: 'Clients', roles: FRONT_DESK },
  { to: '/invoices', label: 'Factures', roles: FRONT_DESK },
  { to: '/cash', label: 'Caisse', roles: FRONT_DESK },
  { to: '/rates', label: 'Tarifs', roles: MANAGEMENT },
  { to: '/reports', label: 'Rapports', roles: FRONT_DESK },
  { to: '/staff', label: 'Personnel', roles: MANAGEMENT },
  { to: '/settings', label: 'Paramètres', roles: MANAGEMENT },
];

export default function Layout() {
  const { user, logout } = useAuth();
  const visible = links.filter((l) => !l.roles || (user && l.roles.includes(user.role)));
  return (
    <div className="layout">
      <aside className="sidebar">
        <div className="brand">🏨 PMS</div>
        <nav>
          {visible.map((l) => (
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
