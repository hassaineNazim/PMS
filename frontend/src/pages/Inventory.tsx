import { useEffect, useState } from 'react';
import dayjs from 'dayjs';
import { api, apiError } from '../api/client';
import type { InventoryCellDto, RoomType } from '../api/types';
import { ROOM_TYPES, ROOM_TYPE_LABELS } from '../api/types';
import { PageHeader } from '../components/ui';
import { t, locale } from '../i18n';

const DAYS = 28;

export default function Inventory() {
  const [from, setFrom] = useState(dayjs().format('YYYY-MM-DD'));
  const [cells, setCells] = useState<InventoryCellDto[]>([]);
  const [error, setError] = useState('');
  const days = Array.from({ length: DAYS }, (_, i) => dayjs(from).add(i, 'day').format('YYYY-MM-DD'));

  useEffect(() => {
    setError('');
    api.get<InventoryCellDto[]>('/inventory', { params: { from, to: dayjs(from).add(DAYS, 'day').format('YYYY-MM-DD') } })
      .then((r) => setCells(r.data)).catch((e) => setError(apiError(e)));
  }, [from]);

  const types = ROOM_TYPES.filter((rt) => cells.some((c) => c.roomType === rt && c.total > 0));
  const get = (d: string, rt: RoomType) => cells.find((c) => c.date === d && c.roomType === rt);
  const totals = (d: string) => cells.filter((c) => c.date === d).reduce(
    (s, c) => ({ total: s.total + c.total, sold: s.sold + c.sold, held: s.held + c.held, available: s.available + c.available }),
    { total: 0, sold: 0, held: 0, available: 0 });

  return (
    <>
      <PageHeader title={t('Disponibilités')} />
      <div className="content">
        <div className="toolbar">
          <div className="row" style={{ maxWidth: 420, alignItems: 'center' }}>
            <button className="btn secondary small" onClick={() => setFrom(dayjs(from).subtract(DAYS, 'day').format('YYYY-MM-DD'))}>‹</button>
            <input type="date" value={from} onChange={(e) => setFrom(e.target.value)} />
            <button className="btn secondary small" onClick={() => setFrom(dayjs(from).add(DAYS, 'day').format('YYYY-MM-DD'))}>›</button>
          </div>
          <div className="muted" style={{ fontSize: 12 }}>{t('Chambres libres à la vente (vendues · réservées pour des groupes)')}</div>
        </div>
        {error && <div className="error">{error}</div>}
        <div className="card scroll-x">
          <table className="dense">
            <thead>
              <tr><th className="left"></th>{days.map((d) => <th key={d}>{new Date(d + 'T00:00:00').toLocaleDateString(locale(), { weekday: 'short' })}<br />{dayjs(d).format('DD/MM')}</th>)}</tr>
            </thead>
            <tbody>
              {types.map((rt) => (
                <tr key={rt}>
                  <td className="left">{t(ROOM_TYPE_LABELS[rt])}</td>
                  {days.map((d) => {
                    const c = get(d, rt);
                    if (!c) return <td key={d}>—</td>;
                    const cls = c.available === 0 ? 'cell-none' : c.available <= Math.max(1, Math.floor(c.total / 5)) ? 'cell-low' : 'cell-ok';
                    return (
                      <td key={d} title={`${t('Total')} ${c.total} · ${t('vendues')} ${c.sold} · ${t('groupes')} ${c.held}`}>
                        <span className={cls}>{c.available}</span>
                        <div className="muted" style={{ fontSize: 10 }}>{c.sold}{c.held ? ` · ${c.held}` : ''}</div>
                      </td>
                    );
                  })}
                </tr>
              ))}
              <tr>
                <td className="left"><strong>{t('Total')}</strong></td>
                {days.map((d) => {
                  const s = totals(d);
                  const occ = s.total ? Math.round(((s.sold + s.held) / s.total) * 100) : 0;
                  return <td key={d}><strong>{s.available}</strong><div className="muted" style={{ fontSize: 10 }}>{occ} %</div></td>;
                })}
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </>
  );
}
