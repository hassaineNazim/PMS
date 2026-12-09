import { useEffect, useState, type FormEvent } from 'react';
import { useParams } from 'react-router-dom';
import dayjs from 'dayjs';
import { api, apiError } from '../api/client';
import type { HotelInfoDto, PublicSearchResultDto, RoomTypeOfferDto, OfferDto, PublicBookingConfirmationDto } from '../api/types';
import { ROOM_TYPE_LABELS, MEAL_PLAN_LABELS, STAY_RULE_LABELS } from '../api/types';
import { LanguageSwitcher, money } from '../components/ui';
import { t, getLang } from '../i18n';

/** Public booking engine of one hotel: /book/:slug (no login). */
export default function BookingEngine() {
  const { slug = '' } = useParams();
  const [hotel, setHotel] = useState<HotelInfoDto | null>(null);
  const [notFound, setNotFound] = useState(false);
  const [search, setSearch] = useState({ checkIn: '', checkOut: '', adults: 2, children: 0 });
  const [result, setResult] = useState<PublicSearchResultDto | null>(null);
  const [chosen, setChosen] = useState<{ type: RoomTypeOfferDto; offer: OfferDto } | null>(null);
  const [confirmation, setConfirmation] = useState<PublicBookingConfirmationDto | null>(null);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    api.get<HotelInfoDto>(`/public/hotels/${slug}`).then((r) => {
      setHotel(r.data);
      const today = dayjs(r.data.today);
      setSearch((s) => ({ ...s, checkIn: today.add(1, 'day').format('YYYY-MM-DD'), checkOut: today.add(3, 'day').format('YYYY-MM-DD') }));
      document.title = r.data.name;
    }).catch(() => setNotFound(true));
  }, [slug]);

  async function find(e?: FormEvent) {
    e?.preventDefault();
    setError(''); setBusy(true); setChosen(null); setResult(null);
    try {
      const r = await api.get<PublicSearchResultDto>(`/public/hotels/${slug}/availability`, { params: search });
      setResult(r.data);
    } catch (err) { setError(apiError(err)); } finally { setBusy(false); }
  }

  if (notFound) return <div className="book"><main><div className="panel">{t('Cet établissement ne propose pas de réservation en ligne.')}</div></main></div>;
  if (!hotel) return <div className="book"><main>{t('Chargement…')}</main></div>;

  return (
    <div className="book">
      <header>
        <div>
          <h1>{hotel.name}</h1>
          <div className="sub">{[hotel.city, hotel.country].filter(Boolean).join(', ')}{hotel.phone ? ` · ${hotel.phone}` : ''}</div>
        </div>
        <LanguageSwitcher compact />
      </header>
      <main>
        {confirmation ? <Confirmation c={confirmation} hotel={hotel} /> : (
          <>
            <form className="panel" onSubmit={find}>
              <div className="row" style={{ alignItems: 'end', flexWrap: 'wrap' }}>
                <div><label>{t('Arrivée')}</label><input type="date" min={hotel.today} value={search.checkIn} onChange={(e) => setSearch({ ...search, checkIn: e.target.value })} required /></div>
                <div><label>{t('Départ')}</label><input type="date" min={search.checkIn} value={search.checkOut} onChange={(e) => setSearch({ ...search, checkOut: e.target.value })} required /></div>
                <div><label>{t('Adultes')}</label><input type="number" min={1} max={6} value={search.adults} onChange={(e) => setSearch({ ...search, adults: +e.target.value })} /></div>
                <div><label>{t('Enfants')}</label><input type="number" min={0} max={6} value={search.children} onChange={(e) => setSearch({ ...search, children: +e.target.value })} /></div>
                <div><button className="btn" disabled={busy}>{busy ? '…' : t('Voir les disponibilités')}</button></div>
              </div>
              <div className="muted" style={{ fontSize: 12, marginTop: 10 }}>
                {t('Arrivée à partir de {in} · départ avant {out}', { in: hotel.checkInTime.slice(0, 5), out: hotel.checkOutTime.slice(0, 5) })}
              </div>
            </form>
            {error && <div className="panel error">{error}</div>}
            {result && !chosen && (
              result.roomTypes.length === 0
                ? <div className="panel">{t('Aucune chambre disponible pour ces dates. Essayez d’autres dates.')}</div>
                : result.roomTypes.map((rt) => (
                  <div className="panel" key={rt.roomType}>
                    <h2 style={{ margin: '0 0 4px', fontFamily: 'Georgia, serif' }}>{t(ROOM_TYPE_LABELS[rt.roomType])}</h2>
                    <div className="muted" style={{ fontSize: 13 }}>
                      {t('Jusqu’à {n} personnes', { n: rt.capacity })}{rt.available <= 3 && ` · ${t('Plus que {n} chambre(s) !', { n: rt.available })}`}
                    </div>
                    {rt.offers.map((o) => (
                      <div className="offer" key={o.ratePlanId}>
                        <div>
                          <strong>{o.ratePlanName}</strong>
                          <div style={{ marginTop: 4 }}>
                            {o.nonRefundable ? <span className="tag nrf">{t('Non remboursable')}</span>
                              : <span className="tag">{o.cancellationDeadlineHours ? t('Annulation gratuite jusqu’à {h} h avant l’arrivée', { h: o.cancellationDeadlineHours }) : t('Annulation gratuite')}</span>}
                            {o.includedMealPlan && o.includedMealPlan !== 'RoomOnly' && <span className="tag">{t(MEAL_PLAN_LABELS[o.includedMealPlan])}</span>}
                            {o.depositRule !== 'None' && <span className="tag nrf">{t('Acompte')} : {t(STAY_RULE_LABELS[o.depositRule])}</span>}
                          </div>
                          {o.description && <div className="muted" style={{ fontSize: 13, marginTop: 4 }}>{o.description}</div>}
                        </div>
                        <div style={{ textAlign: 'end' }}>
                          <div className="price">{money(o.total, result.currency)}</div>
                          <div className="muted" style={{ fontSize: 12 }}>{t('{n} nuits · {avg} / nuit', { n: result.nights, avg: money(o.averagePerNight, result.currency) })}</div>
                          <button className="btn" style={{ marginTop: 6 }} onClick={() => setChosen({ type: rt, offer: o })}>{t('Réserver')}</button>
                        </div>
                      </div>
                    ))}
                  </div>
                ))
            )}
            {result && chosen && (
              <GuestForm slug={slug} search={search} result={result} chosen={chosen}
                onBack={() => setChosen(null)} onDone={setConfirmation} />
            )}
          </>
        )}
      </main>
    </div>
  );
}

function GuestForm({ slug, search, result, chosen, onBack, onDone }: {
  slug: string; search: { checkIn: string; checkOut: string; adults: number; children: number };
  result: PublicSearchResultDto; chosen: { type: RoomTypeOfferDto; offer: OfferDto };
  onBack: () => void; onDone: (c: PublicBookingConfirmationDto) => void;
}) {
  const [g, setG] = useState({ firstName: '', lastName: '', email: '', phone: '', nationality: '', notes: '', acceptConditions: false });
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  async function submit(e: FormEvent) {
    e.preventDefault(); setBusy(true); setError('');
    try {
      const r = await api.post<PublicBookingConfirmationDto>(`/public/hotels/${slug}/bookings`, {
        ...search, roomType: chosen.type.roomType, ratePlanId: chosen.offer.ratePlanId,
        firstName: g.firstName, lastName: g.lastName, email: g.email, phone: g.phone || null, nationality: g.nationality || null,
        notes: g.notes || null, language: getLang(), acceptConditions: g.acceptConditions,
      });
      onDone(r.data);
    } catch (err) { setError(apiError(err)); } finally { setBusy(false); }
  }

  return (
    <form className="panel" onSubmit={submit}>
      <button type="button" className="btn secondary" onClick={onBack}>‹ {t('Retour')}</button>
      <h2 style={{ fontFamily: 'Georgia, serif' }}>{t(ROOM_TYPE_LABELS[chosen.type.roomType])} — {chosen.offer.ratePlanName}</h2>
      <div className="muted">{search.checkIn} → {search.checkOut} · {t('{n} nuits', { n: result.nights })} · <strong>{money(chosen.offer.total, result.currency)}</strong></div>
      <div className="row" style={{ flexWrap: 'wrap' }}>
        <div><label>{t('Prénom')}</label><input value={g.firstName} onChange={(e) => setG({ ...g, firstName: e.target.value })} required /></div>
        <div><label>{t('Nom')}</label><input value={g.lastName} onChange={(e) => setG({ ...g, lastName: e.target.value })} required /></div>
      </div>
      <div className="row" style={{ flexWrap: 'wrap' }}>
        <div><label>{t('E-mail')}</label><input type="email" value={g.email} onChange={(e) => setG({ ...g, email: e.target.value })} required /></div>
        <div><label>{t('Téléphone')}</label><input value={g.phone} onChange={(e) => setG({ ...g, phone: e.target.value })} /></div>
        <div><label>{t('Nationalité')}</label><input value={g.nationality} onChange={(e) => setG({ ...g, nationality: e.target.value })} /></div>
      </div>
      <label>{t('Demandes particulières')}</label>
      <textarea rows={3} value={g.notes} onChange={(e) => setG({ ...g, notes: e.target.value })} placeholder={t('Ne saisissez jamais de numéro de carte bancaire ici.')} />
      <div className="muted" style={{ fontSize: 13, marginTop: 12 }}>
        {chosen.offer.nonRefundable
          ? t('Ce tarif est non remboursable : le montant total est dû même en cas d’annulation ou de non-présentation.')
          : chosen.offer.cancellationDeadlineHours
            ? t('Annulation gratuite jusqu’à {h} h avant l’arrivée ; au-delà, des frais s’appliquent.', { h: chosen.offer.cancellationDeadlineHours })
            : t('Annulation gratuite.')}
        {chosen.offer.depositRule !== 'None' && ` ${t('Un acompte vous sera demandé par l’hôtel.')}`}
      </div>
      <label className="check" style={{ color: '#1f2937' }}>
        <input type="checkbox" checked={g.acceptConditions} onChange={(e) => setG({ ...g, acceptConditions: e.target.checked })} required />
        {t('J’accepte les conditions de réservation et d’annulation.')}
      </label>
      {error && <div className="error">{error}</div>}
      <button className="btn" style={{ marginTop: 14 }} disabled={busy || !g.acceptConditions}>{busy ? '…' : t('Confirmer la réservation')}</button>
    </form>
  );
}

function Confirmation({ c, hotel }: { c: PublicBookingConfirmationDto; hotel: HotelInfoDto }) {
  return (
    <div className="panel">
      <h2 style={{ fontFamily: 'Georgia, serif', marginTop: 0 }}>{t('Merci, votre réservation est confirmée !')}</h2>
      <div style={{ fontSize: 18, margin: '10px 0' }}>{t('Numéro de confirmation')} : <strong>{c.confirmationCode}</strong></div>
      <div className="kv"><span className="muted">{t('Client')}</span><span>{c.guestName}</span></div>
      <div className="kv"><span className="muted">{t('Séjour')}</span><span>{c.checkIn} → {c.checkOut}</span></div>
      <div className="kv"><span className="muted">{t('Chambre')}</span><span>{t(ROOM_TYPE_LABELS[c.roomType])} — {c.ratePlanName}</span></div>
      <div className="kv"><span className="muted">{t('Total')}</span><span>{money(c.total, c.currency)}</span></div>
      {c.depositRequired > 0 && <div className="kv"><span className="muted">{t('Acompte à régler')}</span><span>{money(c.depositRequired, c.currency)}{c.depositDueDate ? ` — ${t('avant le')} ${c.depositDueDate}` : ''}</span></div>}
      <div className="kv"><span className="muted">{t('Annulation')}</span>
        <span>{c.nonRefundable ? t('Non remboursable') : c.freeCancellationUntil ? `${t('Gratuite jusqu’au')} ${dayjs(c.freeCancellationUntil).format('YYYY-MM-DD HH:mm')}` : t('Annulation gratuite')}</span></div>
      <p className="muted" style={{ fontSize: 13 }}>{t('Un e-mail de confirmation vous a été envoyé. Pour toute question : {contact}.', { contact: hotel.phone ?? hotel.email ?? hotel.name })}</p>
    </div>
  );
}
