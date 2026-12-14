import { lazy, Suspense } from 'react';
import { Routes, Route } from 'react-router-dom';
import ProtectedRoute from './components/ProtectedRoute';
import Layout from './components/Layout';
import Login from './pages/Login';

const Dashboard = lazy(() => import('./pages/Dashboard'));
const Reservations = lazy(() => import('./pages/Reservations'));
const Rooms = lazy(() => import('./pages/Rooms'));
const Housekeeping = lazy(() => import('./pages/Housekeeping'));
const Guests = lazy(() => import('./pages/Guests'));
const Invoices = lazy(() => import('./pages/Invoices'));
const CashRegister = lazy(() => import('./pages/CashRegister'));
const Rates = lazy(() => import('./pages/Rates'));
const Reports = lazy(() => import('./pages/Reports'));
const Staff = lazy(() => import('./pages/Staff'));
const UsersPage = lazy(() => import('./pages/UsersPage'));
const SettingsPage = lazy(() => import('./pages/SettingsPage'));

function PageLoader() {
  return (
    <div style={{ padding: 40, textAlign: 'center', color: 'var(--muted, #6c757d)' }}>
      Chargement du module…
    </div>
  );
}

export default function App() {
  return (
    <Suspense fallback={<PageLoader />}>
      <Routes>
        <Route path="/login" element={<Login />} />
        <Route
          element={
            <ProtectedRoute>
              <Layout />
            </ProtectedRoute>
          }
        >
          <Route path="/" element={<Dashboard />} />
          <Route path="/reservations" element={<Reservations />} />
          <Route path="/rooms" element={<Rooms />} />
          <Route path="/housekeeping" element={<Housekeeping />} />
          <Route path="/guests" element={<Guests />} />
          <Route path="/invoices" element={<Invoices />} />
          <Route path="/cash" element={<CashRegister />} />
          <Route path="/rates" element={<Rates />} />
          <Route path="/reports" element={<Reports />} />
          <Route path="/staff" element={<Staff />} />
          <Route path="/users" element={<UsersPage />} />
          <Route path="/settings" element={<SettingsPage />} />
        </Route>
      </Routes>
    </Suspense>
  );
}
