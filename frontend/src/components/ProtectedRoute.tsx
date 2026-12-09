import { Navigate } from 'react-router-dom';
import type { ReactNode } from 'react';
import { useAuth } from '../auth/AuthContext';
import { t } from '../i18n';

export default function ProtectedRoute({ children }: { children: ReactNode }) {
  const { user, loading } = useAuth();
  if (loading) return <div className="center">{t('Chargement…')}</div>;
  if (!user) return <Navigate to="/login" replace />;
  return <>{children}</>;
}
