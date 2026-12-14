import { useEffect, useState } from 'react';
import { api, apiError } from '../api/client';
import type { InvoiceDto, PagedResult } from '../api/types';
import { PageHeader, Badge, money } from '../components/ui';

export default function Invoices() {
  const [items, setItems] = useState<InvoiceDto[]>([]);
  const [page, setPage] = useState(1);
  const [totalPages, setTotalPages] = useState(1);
  const [totalCount, setTotalCount] = useState(0);
  const [error, setError] = useState('');

  function load(p = page) {
    api.get<PagedResult<InvoiceDto>>('/invoices', { params: { page: p, pageSize: 25 } })
      .then((r) => {
        setItems(r.data.items);
        setPage(r.data.page);
        setTotalPages(r.data.totalPages);
        setTotalCount(r.data.totalCount);
      })
      .catch((e) => setError(apiError(e)));
  }

  useEffect(() => { load(page); }, [page]);

  async function downloadPdf(inv: InvoiceDto) {
    try {
      const res = await api.get(`/invoices/${inv.id}/pdf`, { responseType: 'blob' });
      const url = URL.createObjectURL(res.data);
      const a = document.createElement('a');
      a.href = url; a.download = `${inv.number}.pdf`; a.click();
      URL.revokeObjectURL(url);
    } catch (e) { alert(apiError(e)); }
  }

  return (
    <>
      <PageHeader title="Factures" />
      <div className="content">
        {error && <div className="error">{error}</div>}
        <div className="card">
          <table>
            <thead><tr><th>N°</th><th>Client</th><th>Chambre</th><th>Total</th><th>Payé</th><th>Solde</th><th>Statut</th><th></th></tr></thead>
            <tbody>
              {items.map((i) => (
                <tr key={i.id}>
                  <td>{i.number}</td><td>{i.guestName}</td><td>{i.roomNumber}</td>
                  <td>{money(i.total, i.currency)}</td>
                  <td>{money(i.amountPaid, i.currency)}</td>
                  <td style={{ color: i.balanceDue > 0 ? 'var(--red)' : 'var(--green)' }}>{money(i.balanceDue, i.currency)}</td>
                  <td><Badge value={i.status} /></td>
                  <td style={{ textAlign: 'right' }}>
                    <button className="btn secondary small" onClick={() => downloadPdf(i)}>PDF</button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
          {totalPages > 1 && (
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', padding: '12px 16px', borderTop: '1px solid var(--border)' }}>
              <span className="muted" style={{ fontSize: 13 }}>Page {page} sur {totalPages} ({totalCount} factures)</span>
              <div style={{ display: 'flex', gap: 8 }}>
                <button className="btn secondary small" disabled={page <= 1} onClick={() => setPage(p => p - 1)}>Précédent</button>
                <button className="btn secondary small" disabled={page >= totalPages} onClick={() => setPage(p => p + 1)}>Suivant</button>
              </div>
            </div>
          )}
        </div>
      </div>
    </>
  );
}

