export type MealPlan = 'RoomOnly' | 'BedAndBreakfast' | 'HalfBoard' | 'FullBoard';
export type PaymentMethod = 'Cash' | 'CIB' | 'Edahabia' | 'BankTransfer' | 'Cheque' | 'Other';
export type PaymentType = 'Deposit' | 'Balance' | 'Refund';
export type ChargeCategory = 'MiniBar' | 'Restaurant' | 'RoomService' | 'Laundry' | 'Telephone' | 'Spa' | 'Other' | 'CancellationFee' | 'NoShowFee' | 'Adjustment';
export type HousekeepingStatus = 'Clean' | 'Dirty' | 'InProgress' | 'Inspected';
export type CashSessionStatus = 'Open' | 'Closed';

export const MEAL_PLAN_LABELS: Record<MealPlan, string> = {
  RoomOnly: 'Logement seul',
  BedAndBreakfast: 'Petit-déjeuner',
  HalfBoard: 'Demi-pension',
  FullBoard: 'Pension complète',
};

export type RoomStatus = 'Available' | 'Occupied' | 'Dirty' | 'OutOfService';
export type RoomType = 'Single' | 'Double' | 'Twin' | 'Suite' | 'Deluxe';
export type ReservationStatus = 'Confirmed' | 'CheckedIn' | 'CheckedOut' | 'Cancelled' | 'NoShow';
export type InvoiceStatus = 'Draft' | 'Pending' | 'Paid' | 'Cancelled' | 'Refunded';
export type UserRole = 'Admin' | 'Manager' | 'Receptionist' | 'Housekeeping' | 'NightAuditor' | 'Accountant' | 'RevenueManager' | 'FoodAndBeverage';
export type RatePlanKind = 'Public' | 'NonRefundable' | 'Corporate' | 'Package' | 'Group';
export type StayAmountRule = 'None' | 'FirstNight' | 'Percent' | 'FullStay';
export type GuaranteeType = 'None' | 'CreditCard' | 'Deposit' | 'CompanyAccount' | 'Voucher';
export type AccountType = 'Company' | 'TravelAgency' | 'TourOperator';
export type FolioPayer = 'Guest' | 'Account';
export type GroupStatus = 'Tentative' | 'Definite' | 'Cancelled';
export type ChannelMessageType = 'NewBooking' | 'Modification' | 'Cancellation' | 'AriPush';
export type StaffRole = 'Manager' | 'Receptionist' | 'Housekeeper' | 'Maintenance' | 'Security' | 'Other';
export type StaffStatus = 'Active' | 'Inactive' | 'OnLeave';

export interface UserDto {
  id: string;
  tenantId: string;
  email: string;
  fullName: string;
  role: UserRole;
  permissions?: string[];
  tenantName?: string | null;
  businessDate?: string | null;
}

export interface AuthResponse {
  token: string;
  expiresAt: string;
  user: UserDto;
}

export interface RoomDto {
  id: string;
  number: string;
  type: RoomType;
  status: RoomStatus;
  floor?: number | null;
  capacity: number;
  pricePerNight: number;
  description?: string | null;
}

export interface GuestDto {
  id: string;
  firstName: string;
  lastName: string;
  fullName: string;
  email?: string | null;
  phone?: string | null;
  language: string;
  nationality?: string | null;
  documentType?: string | null;
  documentNumber?: string | null;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}

export interface ReservationDto {
  id: string;
  guestId: string;
  guestName: string;
  roomId: string;
  roomNumber: string;
  roomType: RoomType;
  checkIn: string;
  checkOut: string;
  nights: number;
  status: ReservationStatus;
  adults: number;
  children: number;
  mealPlan: MealPlan;
  mealPlanTotal: number;
  roomTotal: number;
  totalAmount: number;
  notes?: string | null;
  accompanyingGuests?: string | null;
  confirmationCode?: string | null;
  source?: string | null;
  ratePlanId?: string | null;
  ratePlanName?: string | null;
  negotiatedRate?: number | null;
  companyAccountId?: string | null;
  companyAccountName?: string | null;
  agencyAccountId?: string | null;
  agencyAccountName?: string | null;
  groupBlockId?: string | null;
  groupName?: string | null;
  channelName?: string | null;
  externalReference?: string | null;
  guaranteeType: GuaranteeType;
  guaranteeReference?: string | null;
  depositRequired: number;
  depositPaid: number;
  depositDueDate?: string | null;
  nonRefundable: boolean;
  cancellationDeadlineHours: number;
  cancellationPenalty: StayAmountRule;
  noShowPenalty: StayAmountRule;
  cancellationFee: number;
  cancellationReason?: string | null;
  cancelledAt?: string | null;
}

export interface AvailableRoomDto {
  roomId: string;
  number: string;
  type: RoomType;
  capacity: number;
  pricePerNight: number;
  nights: number;
  estimatedTotal: number;
  restrictions?: string[] | null;
}

export interface InvoiceDto {
  id: string;
  number: string;
  reservationId: string;
  guestId: string;
  guestName: string;
  roomId: string;
  roomNumber: string;
  checkIn: string;
  checkOut: string;
  nights: number;
  pricePerNight: number;
  roomSubtotal: number;
  mealPlanSubtotal: number;
  extrasSubtotal: number;
  subtotal: number;
  taxRate: number;
  taxAmount: number;
  stampDuty: number;
  total: number;
  amountPaid: number;
  balanceDue: number;
  currency: string;
  status: InvoiceStatus;
  createdAt: string;
  folioId?: string | null;
  companyAccountId?: string | null;
  companyAccountName?: string | null;
  dueDate?: string | null;
  reminderCount?: number;
}

export interface ChargeDto {
  id: string;
  reservationId: string;
  category: ChargeCategory;
  label: string;
  quantity: number;
  unitPrice: number;
  total: number;
  postedAt: string;
  folioId?: string | null;
  businessDate?: string;
}

export interface PaymentLineDto {
  id: string;
  amount: number;
  method: PaymentMethod;
  type: PaymentType;
  stampDuty: number;
  reference?: string | null;
  paidAt: string;
  folioId?: string | null;
  businessDate?: string;
}

export interface FolioDto {
  reservationId: string;
  guestName: string;
  roomNumber: string;
  mealPlan: MealPlan;
  roomSubtotal: number;
  mealPlanSubtotal: number;
  extrasSubtotal: number;
  subtotal: number;
  taxRate: number;
  taxAmount: number;
  stampDuty: number;
  total: number;
  amountPaid: number;
  balanceDue: number;
  currency: string;
  charges: ChargeDto[];
  payments: PaymentLineDto[];
  folios: FolioWindowDto[];
  businessDate: string;
}

export interface FolioWindowDto {
  id: string;
  number: number;
  name: string;
  payer: FolioPayer;
  companyAccountId?: string | null;
  companyAccountName?: string | null;
  carriesStay: boolean;
  roomSubtotal: number;
  mealPlanSubtotal: number;
  extrasSubtotal: number;
  subtotal: number;
  taxAmount: number;
  stampDuty: number;
  total: number;
  amountPaid: number;
  balanceDue: number;
  transferredToAccountAt?: string | null;
  invoiceId?: string | null;
  invoiceNumber?: string | null;
  charges: ChargeDto[];
  payments: PaymentLineDto[];
}

export interface CashSessionDto {
  id: string;
  userName: string;
  openedAt: string;
  closedAt?: string | null;
  openingFloat: number;
  cashMovements: number;
  expectedCash: number;
  countedCash?: number | null;
  discrepancy?: number | null;
  status: CashSessionStatus;
  notes?: string | null;
}

export interface RatePeriodDto {
  id: string;
  name: string;
  roomType?: RoomType | null;
  startDate: string;
  endDate: string;
  pricePerNight: number;
  priority: number;
}

export interface HousekeepingRoomDto {
  roomId: string;
  number: string;
  floor?: number | null;
  status: RoomStatus;
  housekeepingStatus: HousekeepingStatus;
  assignedHousekeeperId?: string | null;
  assignedHousekeeperName?: string | null;
}

export interface MainCouranteEntryDto {
  date: string;
  movement: string;
  guestName: string;
  roomNumber: string;
  checkIn: string;
  checkOut: string;
  status: ReservationStatus;
}

export interface TenantSettingsDto {
  name: string;
  legalName: string;
  address?: string | null;
  city?: string | null;
  country?: string | null;
  phone?: string | null;
  contactEmail?: string | null;
  currency: string;
  defaultTaxRate: number;
  taxId?: string | null;
  statId?: string | null;
  tradeRegister?: string | null;
  taxArticle?: string | null;
  fiscalStampEnabled: boolean;
  fiscalStampRate: number;
  fiscalStampMinimum: number;
  breakfastSupplement: number;
  halfBoardSupplement: number;
  fullBoardSupplement: number;
  timeZoneId?: string | null;
  checkInTime?: string | null;
  checkOutTime?: string | null;
  bookingEngineEnabled?: boolean | null;
  businessDate?: string | null;
  slug?: string | null;
}

export interface StaffDto {
  id: string;
  firstName: string;
  lastName: string;
  fullName: string;
  email?: string | null;
  phone?: string | null;
  role: StaffRole;
  department?: string | null;
  hireDate: string;
  status: StaffStatus;
}

export interface CheckInResult {
  reservationId: string;
  guestName: string;
  roomNumber: string;
  checkOut: string;
  invoiceId: string;
  invoiceNumber: string;
  invoiceTotal: number;
  displayNotified: boolean;
  displayProvider?: string | null;
  displayError?: string | null;
}

export interface TimeSeriesPoint { date: string; value: number; }

export interface DashboardStatsDto {
  rooms: { total: number; available: number; occupied: number; dirty: number; outOfService: number; occupancyRate: number };
  reservations: { total: number; confirmed: number; checkedIn: number; checkedOut: number; cancelled: number };
  revenue: { total: number; thisMonth: number; lastMonth: number; monthGrowth: number; averageInvoice: number; invoiceCount: number };
  guests: { total: number };
  charts: {
    reservationsByDay: TimeSeriesPoint[];
    revenueByDay: TimeSeriesPoint[];
    occupancyByDay: TimeSeriesPoint[];
    roomsByStatus: { available: number; occupied: number; dirty: number; outOfService: number };
    reservationsByStatus: { confirmed: number; checkedIn: number; checkedOut: number; cancelled: number };
  };
}

// ---------------------------------------------------------------- 5-star modules

export interface CancellationQuoteDto {
  fee: number;
  nonRefundable: boolean;
  withinFreePeriod: boolean;
  freeCancellationUntil?: string | null;
  rule: StayAmountRule;
  depositPaid: number;
  currency: string;
}

export interface RatePlanDto {
  id: string;
  code: string;
  name: string;
  description?: string | null;
  kind: RatePlanKind;
  isActive: boolean;
  isPublic: boolean;
  priceAdjustmentPercent: number;
  priceAdjustmentAmount: number;
  includedMealPlan?: MealPlan | null;
  minNights: number;
  maxNights?: number | null;
  minAdvanceDays: number;
  companyAccountId?: string | null;
  requiresGuarantee: boolean;
  cancellationDeadlineHours: number;
  cancellationPenalty: StayAmountRule;
  cancellationPenaltyPercent: number;
  noShowPenalty: StayAmountRule;
  noShowPenaltyPercent: number;
  depositRule: StayAmountRule;
  depositPercent: number;
  depositDueDays: number;
}

export interface RestrictionDto {
  id: string;
  date: string;
  ratePlanId?: string | null;
  roomType?: RoomType | null;
  minStay?: number | null;
  maxStay?: number | null;
  closedToArrival: boolean;
  closedToDeparture: boolean;
  stopSell: boolean;
}

export interface InventoryCellDto {
  date: string;
  roomType: RoomType;
  total: number;
  sold: number;
  held: number;
  available: number;
}

export interface PendingStayDto {
  reservationId: string;
  confirmationCode?: string | null;
  guestName: string;
  roomNumber: string;
  checkIn: string;
  checkOut: string;
  status: ReservationStatus;
  guaranteeType: GuaranteeType;
  depositRequired: number;
  depositPaid: number;
  depositDueDate?: string | null;
}

export interface NightAuditPrecheckDto {
  businessDate: string;
  localDate: string;
  dayIsOver: boolean;
  pendingArrivals: PendingStayDto[];
  pendingDepartures: PendingStayDto[];
  overdueDeposits: PendingStayDto[];
  openCashSessions: number;
  groupsToRelease: string[];
}

export interface NightAuditDto {
  id: string;
  businessDate: string;
  completedAt: string;
  userName: string;
  roomsAvailable: number;
  roomsOccupied: number;
  arrivals: number;
  departures: number;
  noShows: number;
  cancellations: number;
  roomRevenue: number;
  mealPlanRevenue: number;
  extrasRevenue: number;
  paymentsTotal: number;
  occupancyRate: number;
  averageDailyRate: number;
  revPar: number;
}

export interface AccountDto {
  id: string;
  code: string;
  name: string;
  type: AccountType;
  contactName?: string | null;
  email?: string | null;
  phone?: string | null;
  address?: string | null;
  city?: string | null;
  country?: string | null;
  taxId?: string | null;
  statId?: string | null;
  tradeRegister?: string | null;
  taxArticle?: string | null;
  allowDirectBilling: boolean;
  creditLimit: number;
  paymentTermsDays: number;
  commissionPercent: number;
  isActive: boolean;
  notes?: string | null;
  openBalance: number;
}

export interface AgingDto { current: number; days1To30: number; days31To60: number; days61To90: number; over90: number; total: number; }

export interface ReceivableDto {
  invoiceId: string;
  number: string;
  issuedOn: string;
  dueDate?: string | null;
  guestName: string;
  roomNumber?: string | null;
  total: number;
  paid: number;
  balance: number;
  daysOverdue: number;
  reminderCount: number;
  lastReminderAt?: string | null;
  status: InvoiceStatus;
}

export interface StatementDto { account: AccountDto; aging: AgingDto; invoices: ReceivableDto[]; currency: string; }
export interface AgingRowDto { accountId: string; code: string; name: string; type: AccountType; creditLimit: number; aging: AgingDto; }
export interface CommissionRowDto { source: string; name: string; commissionPercent: number; stays: number; roomNights: number; roomRevenue: number; commission: number; }

export interface GroupLineDto { id: string; roomType: RoomType; rooms: number; ratePerNight: number; pickedUp: number; }
export interface GroupDto {
  id: string;
  code: string;
  name: string;
  companyAccountId?: string | null;
  companyAccountName?: string | null;
  contactName?: string | null;
  contactEmail?: string | null;
  contactPhone?: string | null;
  arrivalDate: string;
  departureDate: string;
  cutoffDate: string;
  status: GroupStatus;
  mealPlan: MealPlan;
  roomsBilledToAccount: boolean;
  notes?: string | null;
  releasedAt?: string | null;
  lines: GroupLineDto[];
  roomsBlocked: number;
  roomsPickedUp: number;
  expectedRoomRevenue: number;
}
export interface RoomingLineResult { guestName: string; success: boolean; reservationId?: string | null; roomNumber?: string | null; error?: string | null; }

export interface ChannelMappingDto { id: string; roomType: RoomType; ratePlanId?: string | null; ratePlanCode?: string | null; externalRoomCode: string; externalRateCode: string; }
export interface ChannelDto {
  id: string;
  code: string;
  name: string;
  isActive: boolean;
  commissionPercent: number;
  pushUrl?: string | null;
  hasPushApiKey: boolean;
  secretHint: string;
  lastPushAt?: string | null;
  lastPushSuccess?: boolean | null;
  lastPushError?: string | null;
  mappings: ChannelMappingDto[];
}
export interface ChannelMessageDto {
  id: string;
  createdAt: string;
  type: ChannelMessageType;
  inbound: boolean;
  externalReference?: string | null;
  success: boolean;
  error?: string | null;
  reservationId?: string | null;
  payload?: string | null;
}
export interface PushResultDto { success: boolean; skipped: boolean; error?: string | null; products: number; }

export interface UserAccountDto { id: string; email: string; fullName: string; role: UserRole; isActive: boolean; lastLoginAt?: string | null; createdAt: string; }
export interface RolePermissionsDto { role: UserRole; isCustomized: boolean; locked: boolean; permissions: string[]; }
export interface PermissionMatrixDto { allPermissions: string[]; roles: RolePermissionsDto[]; }
export interface AuditEntryDto { id: string; createdAt: string; userName?: string | null; action: string; entityType?: string | null; entityId?: string | null; success: boolean; errorMessage?: string | null; details?: string | null; }

export interface HotelInfoDto { name: string; city?: string | null; country?: string | null; phone?: string | null; email?: string | null; currency: string; checkInTime: string; checkOutTime: string; today: string; }
export interface OfferDto {
  ratePlanId: string;
  ratePlanCode: string;
  ratePlanName: string;
  description?: string | null;
  kind: RatePlanKind;
  includedMealPlan?: MealPlan | null;
  total: number;
  averagePerNight: number;
  nonRefundable: boolean;
  cancellationDeadlineHours: number;
  depositRule: StayAmountRule;
  depositPercent: number;
}
export interface RoomTypeOfferDto { roomType: RoomType; capacity: number; available: number; offers: OfferDto[]; }
export interface PublicSearchResultDto { checkIn: string; checkOut: string; nights: number; currency: string; roomTypes: RoomTypeOfferDto[]; }
export interface PublicBookingConfirmationDto {
  confirmationCode: string;
  guestName: string;
  checkIn: string;
  checkOut: string;
  roomType: RoomType;
  ratePlanName: string;
  total: number;
  depositRequired: number;
  depositDueDate?: string | null;
  currency: string;
  nonRefundable: boolean;
  freeCancellationUntil?: string | null;
}

export const ROOM_TYPES: RoomType[] = ['Single', 'Double', 'Twin', 'Suite', 'Deluxe'];
export const ROOM_TYPE_LABELS: Record<RoomType, string> = {
  Single: 'Simple', Double: 'Double', Twin: 'Twin (2 lits)', Suite: 'Suite', Deluxe: 'Deluxe',
};
export const RATE_PLAN_KIND_LABELS: Record<RatePlanKind, string> = {
  Public: 'Public (BAR)', NonRefundable: 'Non remboursable', Corporate: 'Entreprise', Package: 'Forfait', Group: 'Groupe',
};
export const STAY_RULE_LABELS: Record<StayAmountRule, string> = {
  None: 'Aucun', FirstNight: '1re nuit', Percent: 'Pourcentage du séjour', FullStay: 'Totalité du séjour',
};
export const GUARANTEE_LABELS: Record<GuaranteeType, string> = {
  None: 'Aucune', CreditCard: 'Carte bancaire (empreinte)', Deposit: 'Acompte', CompanyAccount: 'Compte société', Voucher: 'Voucher agence',
};
export const ACCOUNT_TYPE_LABELS: Record<AccountType, string> = {
  Company: 'Entreprise', TravelAgency: 'Agence de voyage', TourOperator: 'Tour-opérateur',
};
export const ROLE_LABELS: Record<UserRole, string> = {
  Admin: 'Administrateur', Manager: 'Directeur', Receptionist: 'Réceptionniste', Housekeeping: 'Gouvernante',
  NightAuditor: 'Auditeur de nuit', Accountant: 'Comptable', RevenueManager: 'Revenue manager', FoodAndBeverage: 'Restauration',
};
export const CHARGE_CATEGORY_LABELS: Record<ChargeCategory, string> = {
  MiniBar: 'Minibar', Restaurant: 'Restaurant', RoomService: 'Room service', Laundry: 'Blanchisserie', Telephone: 'Téléphone',
  Spa: 'Spa', Other: 'Autre', CancellationFee: "Frais d'annulation", NoShowFee: 'Frais de no-show', Adjustment: 'Ajustement',
};
export const PAYMENT_METHOD_LABELS: Record<PaymentMethod, string> = {
  Cash: 'Espèces', CIB: 'Carte CIB', Edahabia: 'Edahabia', BankTransfer: 'Virement', Cheque: 'Chèque', Other: 'Autre',
};
export const PAYMENT_TYPE_LABELS: Record<PaymentType, string> = { Deposit: 'Acompte', Balance: 'Solde', Refund: 'Remboursement' };
