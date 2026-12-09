import { createContext, useContext, useEffect, useState, type ReactNode } from 'react';
import { api, setToken, getToken } from '../api/client';
import type { AuthResponse, UserDto } from '../api/types';

interface AuthState {
  user: UserDto | null;
  loading: boolean;
  login: (email: string, password: string, tenantSlug?: string) => Promise<void>;
  logout: () => void;
  /** True when the user's role grants the permission (see backend Permissions). */
  can: (permission: string) => boolean;
  refresh: () => Promise<void>;
}

const AuthContext = createContext<AuthState | undefined>(undefined);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<UserDto | null>(null);
  const [loading, setLoading] = useState(true);

  async function refresh() {
    const res = await api.get<UserDto>('/auth/me');
    setUser(res.data);
  }

  useEffect(() => {
    if (!getToken()) {
      setLoading(false);
      return;
    }
    refresh().catch(() => setToken(null)).finally(() => setLoading(false));
  }, []);

  async function login(email: string, password: string, tenantSlug?: string) {
    const res = await api.post<AuthResponse>('/auth/login', { email, password, tenantSlug });
    setToken(res.data.token);
    setUser(res.data.user);
  }

  function logout() {
    setToken(null);
    setUser(null);
    window.location.href = '/login';
  }

  const can = (permission: string) => !!user?.permissions?.includes(permission);

  return (
    <AuthContext.Provider value={{ user, loading, login, logout, can, refresh }}>
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used within AuthProvider');
  return ctx;
}
