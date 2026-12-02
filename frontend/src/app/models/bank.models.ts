export interface BankAccountDto {
  account_ref: string;
  title: string;
  masked_number: string;
  balance_rub: number;
  currency: string;
  type: string;
  status: string;
}

export interface BankCardDto {
  card_ref: string;
  account_ref: string;
  masked_pan: string;
  payment_system: string;
  holder_label: string;
  monthly_limit_rub: number;
  spent_this_month_rub: number;
  status: string;
}

export interface BankTransactionDto {
  transactionId: string;
  accountRef: string;
  cardRef?: string;
  direction: 'debit' | 'credit';
  amount: number;
  currency: string;
  category: string;
  counterpartyName: string;
  purpose: string;
  occurredAtUtc: string;
}

export interface ExecutionStepDto {
  step: number;
  tool: string;
  status: string;
  summary: string;
  arguments?: string | null;
  error_code?: string | null;
  reason?: string | null;
  source?: string | null;
  duration_ms?: number;
}

export interface GroundingReport {
  verified: boolean;
  checked_amounts: number;
  unverified_amounts: number[];
  note: string;
}

export interface PiiProtectionReport {
  fz152Compliant: boolean;
  totalItemsProtected: number;
  hardBlockedSecrets: number;
  protectedByCategory: Record<string, number>;
  warnings: string[];
  vaultEncryptionAlgorithm: string;
}

export interface ConfirmationActionCard {
  intent_id: string;
  action_type: string;
  title: string;
  from_account: string;
  recipient: string;
  amount_rub: number;
  commission_rub: number;
  total_debit_rub: number;
  purpose: string;
  risk_115fz: string;
  expires_at_utc: string;
  confirm_endpoint: string;
  bank_name?: string | null;
  channel?: string | null;
  risk_comment?: string | null;
  currency?: string;
  document_id?: number | null;
}

export type DocumentActionKey =
  | 'sign_and_send'
  | 'sign'
  | 'edit'
  | 'reject'
  | 'recall'
  | 'print_form'
  | 'repeat'
  | 'toggle_favorite';

export interface DocumentSliderItem {
  document_id: number;
  doc_type: string;
  doc_number: string;
  doc_date: string;
  status_id: number;
  status_name: string;
  filter_bucket: 'pending_sign' | 'draft' | 'in_progress' | 'executed' | 'rejected';
  status_color: string;
  icon_name: string;
  business_description?: string | null;
  amount: number;
  currency: string;
  payment_type_label: string;
  counterparty_name: string;
  counterparty_unp: string;
  counterparty_account_masked: string;
  customer_account_masked: string;
  purpose: string;
  is_favorite: boolean;
  allowed_actions: DocumentActionKey[];
  role_restriction_note?: string | null;
}

export interface DocumentSliderGroup {
  group_id: string;
  title: string;
  active_filter: 'all' | 'pending_sign' | 'draft' | 'in_progress' | 'executed' | 'favorites' | 'rejected';
  total_count: number;
  documents: DocumentSliderItem[];
}

export interface B2bDocumentAttributeDto {
  enumName: string;
  value?: string | null;
}

export interface B2bDocumentDetailDto {
  id: number;
  docType: string;
  attributes: B2bDocumentAttributeDto[];
  status: {
    id: number;
    name: string;
    businessDescription?: string | null;
    iconName: string;
    statusColor: string;
  };
  customerCreatorId: number;
  postClientCreatorId?: number | null;
  serviceType: string;
  isFavorite: boolean;
}

export interface B2bDocumentUpdatedEvent {
  documentId: number;
  statusId: number;
  statusName: string;
  statusColor: string;
  isFavorite: boolean;
  businessDescription?: string | null;
  amount?: number;
  purpose?: string;
  docReference?: string | null;
  action: 'sign' | 'reject' | 'edit' | 'favorite';
}

export interface UiNavigationAction {
  screen: 'transfer_card' | 'transfer_phone' | 'erip_payment' | string;
  title: string;
  subtitle: string;
  prefill: Record<string, string>;
}

export interface QuickReplyOption {
  label: string;
  value: string;
  sublabel?: string | null;
}

export interface QuickReplyGroup {
  slot_id: string;
  title: string;
  options: QuickReplyOption[];
}

export interface AccountRequisitesCard {
  account_ref: string;
  title: string;
  recipient_name: string;
  unp: string;
  iban: string;
  currency: string;
  bank_name: string;
  bic: string;
  address?: string | null;
  pdf_url?: string | null;
}

export interface StatementCard {
  statement_id: string;
  document_type: string;
  title: string;
  organization: string;
  unp: string;
  is_consolidated: boolean;
  accounts: string[];
  account_labels: string[];
  date_from: string;
  date_to: string;
  currency: string;
  total_balance: number;
  total_credit: number;
  total_debit: number;
  operations_count: number;
  fee_byn: number;
  pdf_url: string;
  file_name: string;
}

export interface BankChatResponse {
  isSuccess: boolean;
  answerText: string;
  traceId: string;
  sessionId: string;
  executionSteps: ExecutionStepDto[];
  piiProtection: PiiProtectionReport;
  pendingConfirmation?: ConfirmationActionCard | null;
  navigationAction?: UiNavigationAction | null;
  totalLlmCalls: number;
  totalTokensUsed: number;
  errorCode?: string | null;
  planSteps?: string[] | null;
  grounding?: GroundingReport | null;
  quickReplyGroups?: QuickReplyGroup[] | null;
  documentSliders?: DocumentSliderGroup[] | null;
  requisitesCards?: AccountRequisitesCard[] | null;
  statementCards?: StatementCard[] | null;
}

export interface LoginResponse {
  ok: boolean;
  access_token?: string;
  expires_at_utc?: string;
  user?: { client_id: number; display_name: string; role: string };
  error_code?: string;
  message?: string;
}

export interface ConfirmPaymentResponse {
  ok: boolean;
  status?: string;
  intent_id?: string;
  transaction_id?: string;
  amount_rub?: number;
  commission_rub?: number;
  error_code?: string;
  message?: string;
}

export interface IntentResolutionEvent {
  intentId?: string;
  flowId?: string;
  state: 'confirmed' | 'cancelled';
  message: string;
  transactionId?: string;
  card?: ConfirmationActionCard;
}
