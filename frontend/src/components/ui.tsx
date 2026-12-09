import type { ReactNode } from 'react';
import { LANGS, getLang, setLang, t, locale, type Lang } from '../i18n';

export function PageHeader({ title, children }: { title: string; children?: ReactNode }) {
  return (
    <div className="topbar">
      <h1>{title}</h1>
      <div className="topbar-actions">{children}</div>
    </div>
  );
}

export function Modal({ title, onClose, children, wide }: { title: string; onClose: () => void; children: ReactNode; wide?: boolean }) {
  return (
    <div className="modal-overlay" onClick={onClose}>
      <div className={`modal${wide ? ' wide' : ''}`} onClick={(e) => e.stopPropagation()}>
        <h2>{title}</h2>
        {children}
      </div>
    </div>
  );
}

const statusColors: Record<string, string> = {
  Available: 'green', Occupied: 'blue', Dirty: 'amber', OutOfService: 'red',
  Confirmed: 'blue', CheckedIn: 'green', CheckedOut: 'gray', Cancelled: 'red', NoShow: 'red',
  Paid: 'green', Pending: 'amber', Draft: 'gray', Refunded: 'amber',
  Active: 'green', Inactive: 'gray', OnLeave: 'amber',
  Tentative: 'amber', Definite: 'green', Open: 'green', Closed: 'gray',
};

/** Display names of the status values sent by the API. */
const statusLabels: Record<string, string> = {
  Available: 'Disponible', Occupied: 'Occupée', Dirty: 'Sale', OutOfService: 'Hors service',
  Confirmed: 'Confirmée', CheckedIn: 'Arrivé', CheckedOut: 'Parti', Cancelled: 'Annulée', NoShow: 'No-show',
  Paid: 'Payée', Pending: 'En attente', Draft: 'Brouillon', Refunded: 'Remboursée',
  Active: 'Actif', Inactive: 'Inactif', OnLeave: 'En congé', Tentative: 'Option', Definite: 'Confirmé',
  Open: 'Ouverte', Closed: 'Fermée', Clean: 'Propre', InProgress: 'En cours', Inspected: 'Inspectée',
};

export function label(value: string): string {
  return statusLabels[value] ? t(statusLabels[value]) : t(value);
}

export function Badge({ value }: { value: string }) {
  return <span className={`badge ${statusColors[value] ?? 'gray'}`}>{label(value)}</span>;
}

export function money(amount: number, currency = 'DZD') {
  return `${amount.toLocaleString(locale(), { minimumFractionDigits: 2, maximumFractionDigits: 2 })} ${currency}`;
}

export function LanguageSwitcher({ compact }: { compact?: boolean }) {
  return (
    <select className={compact ? 'lang-select compact' : 'lang-select'} value={getLang()}
      onChange={(e) => setLang(e.target.value as Lang)} aria-label="Language">
      {LANGS.map((l) => <option key={l.code} value={l.code}>{l.label}</option>)}
    </select>
  );
}

/** Downloads a file returned by the API (PDF, CSV…). */
export function saveBlob(data: Blob, fileName: string) {
  const url = URL.createObjectURL(data);
  const a = document.createElement('a');
  a.href = url;
  a.download = fileName;
  a.click();
  URL.revokeObjectURL(url);
}
