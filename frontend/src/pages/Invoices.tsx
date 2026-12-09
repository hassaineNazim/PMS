import { useEffect, useState } from 'react';
import { api, apiError } from '../api/client';
import type { InvoiceDto } from '../api/types';
import { PageHeader, Badge, money, saveBlob } from '../components/ui';
import { t, LANGS, type Lang } from '../i18n';

export default function Invoices() {
  const [items, setItems] = useState<InvoiceDto[]>([]);
  const [docLang, setDocLang] = useState<Lang | ''>('');
  const [search, setSearch] = useState('');
  const [error, setError] = useState('');

  useEffect(() => {
    api.get<InvoiceDto[]>('/invoices').then((r) => setItems(r.data)).catch((e) => setError(apiError(e)));
  }, []);

  async function downloadPdf(inv: InvoiceDto) {
    try {
      // Empty = the guest's language (documents follow the client, not the receptionist).
      const res = await api.get(`/invoices/${inv.id}/pdf`, { params: { lang: docLang || undefined }, responseType: 'blob' });
      saveBlob(res.data, `${inv.number}.pdf`);
    } catch (e) { alert(apiError(e)); }
  }

  const q = search.trim().toLowerCase();
  const visible = q ? items.filter((i) => [i.number, i.guestName, i.roomNumber, i.companyAccountName].some((v) => v?.toLowerCase().includes(q))) : items;

  return (
    <>
      <PageHeader title={t('Factures')} />
      <div className="content">
        {error && <div className="error">{error}</div>}
        <div className="toolbar">
          <input placeholder={t('Rechercher (n°, client, société…)')} value={search} onChange={(e) => setSearch(e.target.value)} style={{ maxWidth: 360 }} />
          <div className="row" style={{ maxWidth: 320, alignItems: 'center' }}>
            <span className="muted" style={{ fontSize: 13 }}>{t('Langue des PDF')}</span>
            <select value={docLang} onChange={(e) => setDocLang(e.target.value as Lang | '')}>
              <option value="">{t('Langue du client')}</option>
              {LANGS.map((l) => <option key={l.code} value={l.code}>{l.label}</option>)}
            </select>
          </div>
        </div>
        <div className="card scroll-x">
          <table>
            <thead><tr>
              <th>{t('N°')}</th><th>{t('Client')}</th><th>{t('Chambre')}</th><th>{t('Facturé à')}</th><th>{t('Échéance')}</th>
              <th>{t('Total')}</th><th>{t('Payé')}</th><th>{t('Solde')}</th><th>{t('Statut')}</th><th></th>
            </tr></thead>
            <tbody>
              {visible.map((i) => (
                <tr key={i.id}>
                  <td>{i.number}</td><td>{i.guestName}</td><td>{i.roomNumber}</td>
                  <td>{i.companyAccountName ?? '—'}</td>
                  <td>{i.dueDate ?? '—'}</td>
                  <td>{money(i.total, i.currency)}</td>
                  <td>{money(i.amountPaid, i.currency)}</td>
                  <td style={{ color: i.balanceDue > 0 ? 'var(--red)' : 'var(--green)' }}>{money(i.balanceDue, i.currency)}</td>
                  <td><Badge value={i.status} /></td>
                  <td style={{ textAlign: 'end' }}>
                    <button className="btn secondary small" onClick={() => downloadPdf(i)}>PDF</button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </>
  );
}
