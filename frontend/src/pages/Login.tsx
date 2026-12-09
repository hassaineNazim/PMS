import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';
import { apiError } from '../api/client';
import { t } from '../i18n';
import { LanguageSwitcher } from '../components/ui';

export default function Login() {
  const { login } = useAuth();
  const navigate = useNavigate();
  // Demo credentials are only pre-filled in the Vite dev server, never in a build.
  const [email, setEmail] = useState(import.meta.env.DEV ? 'admin@demo.com' : '');
  const [password, setPassword] = useState(import.meta.env.DEV ? 'admin123' : '');
  const [tenantSlug, setTenantSlug] = useState('demo');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  async function onSubmit(e: FormEvent) {
    e.preventDefault();
    setError('');
    setBusy(true);
    try {
      await login(email, password, tenantSlug || undefined);
      navigate('/');
    } catch (err) {
      setError(apiError(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="center">
      <form className="card login-card" onSubmit={onSubmit}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
          <h1>🏨 PMS</h1>
          <LanguageSwitcher compact />
        </div>
        <div className="muted">{t("Gestion hôtelière")}</div>

        <label>{t("Établissement (slug)")}</label>
        <input value={tenantSlug} onChange={(e) => setTenantSlug(e.target.value)} placeholder="demo" />

        <label>{t("Email")}</label>
        <input type="email" value={email} onChange={(e) => setEmail(e.target.value)} required />

        <label>{t("Mot de passe")}</label>
        <input type="password" value={password} onChange={(e) => setPassword(e.target.value)} required />

        {error && <div className="error">{error}</div>}

        <button className="btn" style={{ width: '100%', marginTop: 18 }} disabled={busy}>
          {busy ? t('Connexion…') : t('Se connecter')}
        </button>
        {import.meta.env.DEV && (
          <p className="hint">{t("Démo : admin@demo.com / admin123 (établissement « demo »)")}</p>
        )}
      </form>
    </div>
  );
}
