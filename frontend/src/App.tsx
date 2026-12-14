import { Suspense, lazy } from 'react';
import { Routes, Route } from 'react-router-dom';
import ProtectedRoute from './components/ProtectedRoute';
import Layout from './components/Layout';
import Login from './pages/Login';
import { t } from './i18n';

const Dashboard = lazy(() => import('./pages/Dashboard'));
const Reservations = lazy(() => import('./pages/Reservations'));
const Rooms = lazy(() => import('./pages/Rooms'));
const Guests = lazy(() => import('./pages/Guests'));
const Invoices = lazy(() => import('./pages/Invoices'));
const Staff = lazy(() => import('./pages/Staff'));
const CashRegister = lazy(() => import('./pages/CashRegister'));
const Housekeeping = lazy(() => import('./pages/Housekeeping'));
const Rates = lazy(() => import('./pages/Rates'));
const Reports = lazy(() => import('./pages/Reports'));
const SettingsPage = lazy(() => import('./pages/SettingsPage'));
const NightAudit = lazy(() => import('./pages/NightAudit'));
const Accounts = lazy(() => import('./pages/Accounts'));
const Groups = lazy(() => import('./pages/Groups'));
const Inventory = lazy(() => import('./pages/Inventory'));
const Channels = lazy(() => import('./pages/Channels'));
const Users = lazy(() => import('./pages/Users'));
const AuditLog = lazy(() => import('./pages/AuditLog'));
const BookingEngine = lazy(() => import('./pages/BookingEngine'));

export default function App() {
  return (
    <Suspense fallback={<div className="muted" style={{ padding: 40, textAlign: 'center' }}>{t('Chargement…')}</div>}>
    <Routes>
      <Route path="/login" element={<Login />} />
      <Route path="/book/:slug" element={<BookingEngine />} />
      <Route
        element={
          <ProtectedRoute>
            <Layout />
          </ProtectedRoute>
        }
      >
        <Route path="/" element={<Dashboard />} />
        <Route path="/reservations" element={<Reservations />} />
        <Route path="/inventory" element={<Inventory />} />
        <Route path="/groups" element={<Groups />} />
        <Route path="/rooms" element={<Rooms />} />
        <Route path="/housekeeping" element={<Housekeeping />} />
        <Route path="/guests" element={<Guests />} />
        <Route path="/accounts" element={<Accounts />} />
        <Route path="/invoices" element={<Invoices />} />
        <Route path="/cash" element={<CashRegister />} />
        <Route path="/night-audit" element={<NightAudit />} />
        <Route path="/rates" element={<Rates />} />
        <Route path="/channels" element={<Channels />} />
        <Route path="/reports" element={<Reports />} />
        <Route path="/staff" element={<Staff />} />
        <Route path="/users" element={<Users />} />
        <Route path="/audit" element={<AuditLog />} />
        <Route path="/settings" element={<SettingsPage />} />
      </Route>
    </Routes>
    </Suspense>
  );
}
