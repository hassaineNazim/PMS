import { Fragment, useEffect, useState } from 'react';
import dayjs from 'dayjs';
import { api, apiError } from '../api/client';
import type { AuditEntryDto, PagedResult } from '../api/types';
import { PageHeader } from '../components/ui';
import { t } from '../i18n';

export default function AuditLog() {
  const [filters, setFilters] = useState({
    from: dayjs().subtract(7, 'day').format('YYYY-MM-DD'), to: dayjs().format('YYYY-MM-DD'), user: '', action: '', entityType: '',
  });
  const [page, setPage] = useState(1);
  const [data, setData] = useState<PagedResult<AuditEntryDto> | null>(null);
  const [open, setOpen] = useState<string | null>(null);
  const [error, setError] = useState('');

  useEffect(() => {
    setError('');
    const params = Object.fromEntries(Object.entries({ ...filters, page, pageSize: 50 }).filter(([, v]) => v !== ''));
    api.get<PagedResult<AuditEntryDto>>('/admin/audit', { params }).then((r) => setData(r.data)).catch((e) => setError(apiError(e)));
  }, [filters, page]);

  const set = (k: keyof typeof filters, v: string) => { setFilters((f) => ({ ...f, [k]: v })); setPage(1); };

  return (
    <>
      <PageHeader title={t('Journal d’audit')} />
      <div className="content">
        <div className="muted" style={{ fontSize: 13, marginBottom: 10 }}>
          {t('Toutes les créations, modifications et suppressions, ainsi que les connexions, sont enregistrées. Le journal est en ajout seul : il ne peut être ni modifié ni effacé, même en base de données.')}
        </div>
        <div className="card" style={{ marginBottom: 14 }}>
          <div className="row">
            <div><label>{t('Du')}</label><input type="date" value={filters.from} onChange={(e) => set('from', e.target.value)} /></div>
            <div><label>{t('Au')}</label><input type="date" value={filters.to} onChange={(e) => set('to', e.target.value)} /></div>
            <div><label>{t('Utilisateur')}</label><input value={filters.user} onChange={(e) => set('user', e.target.value)} /></div>
            <div><label>{t('Action')}</label><input value={filters.action} onChange={(e) => set('action', e.target.value)} placeholder="login, update…" /></div>
            <div><label>{t('Objet')}</label><input value={filters.entityType} onChange={(e) => set('entityType', e.target.value)} placeholder="Reservation, Payment…" /></div>
          </div>
        </div>
        {error && <div className="error">{error}</div>}
        <div className="card scroll-x">
          <table>
            <thead><tr><th>{t('Date')}</th><th>{t('Utilisateur')}</th><th>{t('Action')}</th><th>{t('Objet')}</th><th>{t('Résultat')}</th><th></th></tr></thead>
            <tbody>
              {data?.items.map((a) => (
                <Fragment key={a.id}>
                  <tr>
                    <td style={{ whiteSpace: 'nowrap' }}>{dayjs(a.createdAt).format('YYYY-MM-DD HH:mm:ss')}</td>
                    <td>{a.userName ?? t('système')}</td>
                    <td>{a.action}</td>
                    <td>{a.entityType ?? '—'}{a.entityId && <span className="muted" style={{ fontSize: 11 }}> {a.entityId.slice(0, 8)}</span>}</td>
                    <td style={{ color: a.success ? 'var(--green)' : 'var(--red)' }}>{a.success ? t('OK') : a.errorMessage ?? t('échec')}</td>
                    <td>{a.details && <button className="btn secondary small" onClick={() => setOpen(open === a.id ? null : a.id)}>{t('Détails')}</button>}</td>
                  </tr>
                  {open === a.id && <tr><td colSpan={6}><pre className="payload">{pretty(a.details)}</pre></td></tr>}
                </Fragment>
              ))}
              {data && data.items.length === 0 && <tr><td colSpan={6} className="muted">{t('Aucune entrée.')}</td></tr>}
            </tbody>
          </table>
          {data && data.totalPages > 1 && (
            <div className="pager">
              <button className="btn secondary small" disabled={page <= 1} onClick={() => setPage(page - 1)}>‹</button>
              <span>{t('Page {p} / {n}', { p: data.page, n: data.totalPages })} · {data.totalCount}</span>
              <button className="btn secondary small" disabled={page >= data.totalPages} onClick={() => setPage(page + 1)}>›</button>
            </div>
          )}
        </div>
      </div>
    </>
  );
}

function pretty(details?: string | null) {
  if (!details) return '';
  try { return JSON.stringify(JSON.parse(details), null, 2); } catch { return details; }
}
