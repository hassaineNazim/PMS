import { Fragment, useEffect, useState, type FormEvent } from 'react';
import dayjs from 'dayjs';
import { api, apiError } from '../api/client';
import type { ChannelDto, ChannelMessageDto, RatePlanDto, RoomType, PushResultDto, TenantSettingsDto } from '../api/types';
import { ROOM_TYPES, ROOM_TYPE_LABELS } from '../api/types';
import { PageHeader, Modal } from '../components/ui';
import { t } from '../i18n';

export default function Channels() {
  const [items, setItems] = useState<ChannelDto[]>([]);
  const [editing, setEditing] = useState<ChannelDto | 'new' | null>(null);
  const [logFor, setLogFor] = useState<ChannelDto | null>(null);
  const [secret, setSecret] = useState<{ channel: ChannelDto; value: string } | null>(null);
  const [slug, setSlug] = useState('');
  const [error, setError] = useState('');
  const [info, setInfo] = useState('');

  function load() { api.get<ChannelDto[]>('/channels').then((r) => setItems(r.data)).catch((e) => setError(apiError(e))); }
  useEffect(() => {
    load();
    api.get<TenantSettingsDto>('/settings').then((r) => setSlug(r.data.slug ?? '')).catch(() => {});
  }, []);

  async function regenerate(c: ChannelDto) {
    if (!confirm(t('Générer une nouvelle clé secrète ? L’ancienne cessera de fonctionner immédiatement.'))) return;
    try {
      const res = await api.post<{ secret: string }>(`/channels/${c.id}/secret`);
      setSecret({ channel: c, value: res.data.secret }); load();
    } catch (e) { setError(apiError(e)); }
  }
  async function push(c: ChannelDto) {
    setError(''); setInfo('');
    try {
      const res = await api.post<PushResultDto>(`/channels/${c.id}/push`, null, { params: { days: 365, force: true } });
      setInfo(res.data.success ? t('Disponibilités envoyées ({n} produits).', { n: res.data.products }) : `${t('Échec de l’envoi')} : ${res.data.error}`);
      load();
    } catch (e) { setError(apiError(e)); }
  }
  async function remove(c: ChannelDto) {
    if (!confirm(t('Supprimer le canal {c} ?', { c: c.code }))) return;
    try { await api.delete(`/channels/${c.id}`); load(); } catch (e) { setError(apiError(e)); }
  }

  const webhook = (c: ChannelDto) => `${window.location.origin}/api/public/channels/${slug || '<hotel>'}/${c.code}/reservations`;

  return (
    <>
      <PageHeader title={t('Channel manager')}>
        <button className="btn" onClick={() => setEditing('new')}>+ {t('Nouveau canal')}</button>
      </PageHeader>
      <div className="content">
        {error && <div className="notice danger">{error}</div>}
        {info && <div className="notice">{info}</div>}
        <div className="notice">
          {t('Les canaux (OTA, GDS, channel manager) envoient leurs réservations au webhook signé (HMAC-SHA256 sur « timestamp.corps », en-têtes X-Pms-Timestamp et X-Pms-Signature). Le PMS leur pousse les disponibilités, prix et restrictions toutes les 10 minutes lorsqu’ils changent.')}
        </div>
        {slug && (
          <div className="notice">
            {t('Moteur de réservation de votre site')} : <a href={`/book/${slug}`} target="_blank" rel="noreferrer"><strong>{window.location.origin}/book/{slug}</strong></a>
          </div>
        )}
        {items.map((c) => (
          <div key={c.id} className="card" style={{ marginBottom: 14, opacity: c.isActive ? 1 : 0.6 }}>
            <div className="toolbar" style={{ marginBottom: 8 }}>
              <div>
                <strong style={{ fontSize: 16 }}>{c.name}</strong> <span className="muted">({c.code})</span>
                {c.commissionPercent > 0 && <span className="cell-info">{c.commissionPercent} %</span>}
                {!c.isActive && <span className="cell-flag">{t('inactif')}</span>}
              </div>
              <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
                {c.pushUrl && <button className="btn small" onClick={() => push(c)}>{t('Envoyer les disponibilités')}</button>}
                <button className="btn secondary small" onClick={() => setLogFor(c)}>{t('Journal')}</button>
                <button className="btn secondary small" onClick={() => regenerate(c)}>{t('Nouvelle clé')}</button>
                <button className="btn secondary small" onClick={() => setEditing(c)}>{t('Modifier')}</button>
                <button className="btn danger small" onClick={() => remove(c)}>{t('Suppr.')}</button>
              </div>
            </div>
            <div className="kv"><span className="muted">{t('Webhook réservations')}</span><code style={{ fontSize: 12 }}>{webhook(c)}</code></div>
            <div className="kv"><span className="muted">{t('Clé secrète')}</span><span>{c.secretHint}</span></div>
            <div className="kv"><span className="muted">{t('URL de push ARI')}</span><span>{c.pushUrl ?? '—'}{c.hasPushApiKey ? ` · ${t('clé API configurée')}` : ''}</span></div>
            <div className="kv"><span className="muted">{t('Dernier envoi')}</span>
              <span style={{ color: c.lastPushSuccess === false ? 'var(--red)' : undefined }}>
                {c.lastPushAt ? `${dayjs(c.lastPushAt).format('YYYY-MM-DD HH:mm')} — ${c.lastPushSuccess ? t('OK') : c.lastPushError ?? t('échec')}` : '—'}
              </span></div>
            <div style={{ marginTop: 8 }}>
              {c.mappings.map((m) => (
                <span key={m.id} className="cell-info" style={{ marginInlineEnd: 6 }}>
                  {t(ROOM_TYPE_LABELS[m.roomType])}{m.ratePlanCode ? ` / ${m.ratePlanCode}` : ''} → {m.externalRoomCode}:{m.externalRateCode}
                </span>
              ))}
              {c.mappings.length === 0 && <span className="muted">{t('Aucun produit mappé : le canal ne peut rien vendre.')}</span>}
            </div>
          </div>
        ))}
        {items.length === 0 && <div className="card muted">{t('Aucun canal configuré.')}</div>}
      </div>
      {editing && <ChannelForm channel={editing === 'new' ? null : editing} onClose={() => setEditing(null)}
        onSaved={(s) => { setEditing(null); load(); if (s) setSecret(s); }} />}
      {logFor && <MessageLog channel={logFor} onClose={() => setLogFor(null)} />}
      {secret && (
        <Modal title={t('Clé secrète — {c}', { c: secret.channel.name })} onClose={() => setSecret(null)}>
          <div className="notice warn">{t('Copiez cette clé maintenant et transmettez-la au canal par un moyen sûr : elle ne sera plus jamais affichée.')}</div>
          <pre className="payload" style={{ fontSize: 14 }}>{secret.value}</pre>
          <div style={{ textAlign: 'end', marginTop: 12 }}><button className="btn" onClick={() => setSecret(null)}>{t('J’ai copié la clé')}</button></div>
        </Modal>
      )}
    </>
  );
}

function ChannelForm({ channel, onClose, onSaved }: {
  channel: ChannelDto | null; onClose: () => void; onSaved: (secret?: { channel: ChannelDto; value: string }) => void;
}) {
  const [plans, setPlans] = useState<RatePlanDto[]>([]);
  const [f, setF] = useState({
    code: channel?.code ?? '', name: channel?.name ?? '', isActive: channel?.isActive ?? true,
    commissionPercent: channel?.commissionPercent ?? 15, pushUrl: channel?.pushUrl ?? '', pushApiKey: '', removeKey: false,
  });
  const [mappings, setMappings] = useState<{ roomType: RoomType; ratePlanId: string; externalRoomCode: string; externalRateCode: string }[]>(
    channel?.mappings.map((m) => ({ roomType: m.roomType, ratePlanId: m.ratePlanId ?? '', externalRoomCode: m.externalRoomCode, externalRateCode: m.externalRateCode })) ?? []);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  useEffect(() => { api.get<RatePlanDto[]>('/rate-plans').then((r) => setPlans(r.data.filter((p) => p.isPublic))).catch(() => {}); }, []);

  async function submit(e: FormEvent) {
    e.preventDefault(); setBusy(true); setError('');
    const body = {
      code: f.code, name: f.name, isActive: f.isActive, commissionPercent: f.commissionPercent, pushUrl: f.pushUrl || null,
      pushApiKey: f.removeKey ? '' : f.pushApiKey || null,
      mappings: mappings.map((m) => ({ ...m, ratePlanId: m.ratePlanId || null })),
    };
    try {
      if (channel) { await api.put(`/channels/${channel.id}`, body); onSaved(); }
      else {
        const created = await api.post<ChannelDto>('/channels', body);
        const s = await api.post<{ secret: string }>(`/channels/${created.data.id}/secret`);
        onSaved({ channel: created.data, value: s.data.secret });
      }
    } catch (err) { setError(apiError(err)); } finally { setBusy(false); }
  }

  const update = (i: number, patch: Partial<(typeof mappings)[number]>) => setMappings(mappings.map((m, j) => j === i ? { ...m, ...patch } : m));

  return (
    <Modal title={channel ? channel.name : t('Nouveau canal')} onClose={onClose} wide>
      <form onSubmit={submit}>
        <div className="grid cols-3">
          <div><label>{t('Code')}</label><input value={f.code} onChange={(e) => setF({ ...f, code: e.target.value.toUpperCase() })} required /></div>
          <div><label>{t('Nom')}</label><input value={f.name} onChange={(e) => setF({ ...f, name: e.target.value })} required /></div>
          <div><label>{t('Commission (%)')}</label><input type="number" min={0} max={100} step="0.5" value={f.commissionPercent} onChange={(e) => setF({ ...f, commissionPercent: +e.target.value })} /></div>
          <div><label>{t('URL de push ARI (https)')}</label><input value={f.pushUrl} onChange={(e) => setF({ ...f, pushUrl: e.target.value })} placeholder="https://" /></div>
          <div><label>{t('Clé API du canal')}</label><input type="password" autoComplete="new-password" value={f.pushApiKey} disabled={f.removeKey}
            onChange={(e) => setF({ ...f, pushApiKey: e.target.value })} placeholder={channel?.hasPushApiKey ? t('inchangée') : ''} /></div>
          <div>
            <label className="check"><input type="checkbox" checked={f.isActive} onChange={(e) => setF({ ...f, isActive: e.target.checked })} />{t('Actif')}</label>
            {channel?.hasPushApiKey && <label className="check"><input type="checkbox" checked={f.removeKey} onChange={(e) => setF({ ...f, removeKey: e.target.checked })} />{t('Supprimer la clé API')}</label>}
          </div>
        </div>
        <h3 style={{ marginBottom: 6 }}>{t('Produits mappés')}</h3>
        {mappings.map((m, i) => (
          <div className="row" key={i} style={{ marginBottom: 6, alignItems: 'end' }}>
            <div><label>{t('Type de chambre')}</label>
              <select value={m.roomType} onChange={(e) => update(i, { roomType: e.target.value as RoomType })}>{ROOM_TYPES.map((rt) => <option key={rt} value={rt}>{t(ROOM_TYPE_LABELS[rt])}</option>)}</select></div>
            <div><label>{t('Plan tarifaire')}</label>
              <select value={m.ratePlanId} onChange={(e) => update(i, { ratePlanId: e.target.value })}>
                <option value="">{t('Prix de base')}</option>{plans.map((p) => <option key={p.id} value={p.id}>{p.code}</option>)}
              </select></div>
            <div><label>{t('Code chambre du canal')}</label><input value={m.externalRoomCode} onChange={(e) => update(i, { externalRoomCode: e.target.value })} required /></div>
            <div><label>{t('Code tarif du canal')}</label><input value={m.externalRateCode} onChange={(e) => update(i, { externalRateCode: e.target.value })} required /></div>
            <div style={{ flex: '0 0 auto' }}><button type="button" className="btn danger small" onClick={() => setMappings(mappings.filter((_, j) => j !== i))}>×</button></div>
          </div>
        ))}
        <button type="button" className="btn secondary small" onClick={() => setMappings([...mappings, { roomType: 'Double', ratePlanId: '', externalRoomCode: '', externalRateCode: '' }])}>+ {t('Produit')}</button>
        {error && <div className="error">{error}</div>}
        <div style={{ marginTop: 18, display: 'flex', gap: 10, justifyContent: 'flex-end' }}>
          <button type="button" className="btn secondary" onClick={onClose}>{t('Annuler')}</button>
          <button className="btn" disabled={busy}>{busy ? '…' : t('Enregistrer')}</button>
        </div>
      </form>
    </Modal>
  );
}

const TYPE_LABELS: Record<string, string> = { NewBooking: 'Nouvelle réservation', Modification: 'Modification', Cancellation: 'Annulation', AriPush: 'Envoi ARI' };

function MessageLog({ channel, onClose }: { channel: ChannelDto; onClose: () => void }) {
  const [items, setItems] = useState<ChannelMessageDto[]>([]);
  const [open, setOpen] = useState<string | null>(null);
  const [error, setError] = useState('');
  useEffect(() => {
    api.get<ChannelMessageDto[]>(`/channels/${channel.id}/messages`).then((r) => setItems(r.data)).catch((e) => setError(apiError(e)));
  }, [channel.id]);
  return (
    <Modal title={`${t('Journal')} — ${channel.name}`} onClose={onClose} wide>
      {error && <div className="error">{error}</div>}
      <table>
        <thead><tr><th>{t('Date')}</th><th>{t('Sens')}</th><th>{t('Type')}</th><th>{t('Référence')}</th><th>{t('Résultat')}</th><th></th></tr></thead>
        <tbody>
          {items.map((m) => (
            <Fragment key={m.id}>
              <tr>
                <td>{dayjs(m.createdAt).format('YYYY-MM-DD HH:mm:ss')}</td>
                <td>{m.inbound ? `⬇ ${t('reçu')}` : `⬆ ${t('envoyé')}`}</td>
                <td>{t(TYPE_LABELS[m.type] ?? m.type)}</td>
                <td>{m.externalReference ?? '—'}</td>
                <td style={{ color: m.success ? 'var(--green)' : 'var(--red)' }}>{m.success ? t('OK') : m.error}</td>
                <td>{m.payload && <button className="btn secondary small" onClick={() => setOpen(open === m.id ? null : m.id)}>{t('Contenu')}</button>}</td>
              </tr>
              {open === m.id && <tr><td colSpan={6}><pre className="payload">{m.payload}</pre></td></tr>}
            </Fragment>
          ))}
          {items.length === 0 && <tr><td colSpan={6} className="muted">{t('Aucun message.')}</td></tr>}
        </tbody>
      </table>
    </Modal>
  );
}
