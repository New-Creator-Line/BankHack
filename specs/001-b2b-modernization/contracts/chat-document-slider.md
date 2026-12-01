# Contract: Слайдбары документов в чате и шторка документа (`ai-agent-modal` + `document-detail-sheet`)

**Visual Reference**: [Татьяна Ставпец.pdf](../../../data/hackathon_docs/%D0%A2%D0%B0%D1%82%D1%8C%D1%8F%D0%BD%D0%B0%20%D0%A1%D1%82%D0%B0%D0%B2%D0%BF%D0%B5%D1%86.pdf) — **Слайд 6 («Раздел Документы»)** и **Слайд 12 («Удобства в интерфейсе: пакетные действия и избранное»)**.  
**Scope Rule**: Изменения касаются **только** модального окна чата (`ai-agent-modal.component.*`) и новой нижней шторки документа (`document-detail-sheet.component.*`). Общий дизайн вкладок приложения не изменяется.

---

## 1. Расширение контракта ответа агента (`BankChatResponse` -> JSON)

В `src/TeaMate.Core/Banking/BankAgentContracts.cs` и `frontend/src/app/models/bank.models.ts` добавляется опциональное поле `documentSliders`:

```typescript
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
  doc_type: string;                  // "PAYDOCBY"
  doc_number: string;                // "2026201"
  doc_date: string;                  // "01.12.2026"
  status_id: number;                 // 17000 | 17010 | 17015 | 17020 | 17041 | 17050
  status_name: string;               // "Готов к подписанию" / "Исполнен" / "Отклонен" ...
  filter_bucket: 'pending_sign' | 'draft' | 'in_progress' | 'executed' | 'rejected';
  status_color: string;              // "#F5A623" | "#2B7DE9" | "#21A19A" | "#E53935" | "#6B7280"
  icon_name: string;                 // "InProgress" | "Success" | "Warning" | "Error"
  business_description?: string | null;
  amount: number;                    // 1450.00
  currency: string;                  // "BYN"
  payment_type_label: string;        // "Платеж юридическому лицу"
  counterparty_name: string;         // "ООО Альфа"
  counterparty_unp: string;          // "200000101"
  counterparty_account_masked: string; // "BY02B***********0000"
  customer_account_masked: string;   // "BY02B***********0010"
  purpose: string;
  is_favorite: boolean;
  allowed_actions: DocumentActionKey[];
  role_restriction_note?: string | null; // Например: "Подписание доступно только руководителю/ИП"
}

export interface DocumentSliderGroup {
  group_id: string;                  // "docs_pending_sign"
  title: string;                     // "Документы на подпись (3)"
  active_filter: 'all' | 'pending_sign' | 'draft' | 'in_progress' | 'executed' | 'favorites' | 'rejected';
  total_count: number;
  documents: DocumentSliderItem[];
}
```

Правило формирования на бэкенде (`Tool-Driven`):
- При вызове `get_client_documents` инструмент возвращает детерминированный `DocumentSliderGroup` с полным набором релевантных документов (или предфильтрованных по запросу пользователя, но с сохранением возможности переключения пиллами в UI).
- Текст LLM над слайдбаром содержит краткую сводку (1–2 предложения) со ссылкой на источник API и без простыни дублирующих реквизитов.

---

## 2. Визуальная спецификация слайдбара в чате (Слайд 6 левый экран + Слайд 12)

Внутри `.bot-bubble` (сразу после `.md-content`) при наличии `m.documentSliders?.length`:

1. **Заголовок блока и счётчик:** например, `Документы на подпись · 3`.
2. **Строка фильтр-пиллов (горизонтальный скролл `.no-scrollbar`):**
   - Пиллы: `Все`, `На подпись`, `Черновики`, `В обработке`, `Исполненные`, `Избранные`, `Отклоненные`.
   - Стилизация со Слайда 6: активный пилл — фон `#111827`, текст `#FFFFFF`, скругление `999px`; неактивный — фон `#F3F4F6`, текст `#374151`.
   - Переключение пилла фильтрует карточки слайдбара мгновенно на клиенте (или подгружает все статусы, если изначально загружен срез).
3. **Горизонтальный слайдбар карточек (`.doc-slider`):**
   - `display: flex; gap: 10px; overflow-x: auto; scroll-snap-type: x mandatory;`
   - **Карточка документа (`.doc-card`, ширина `260px`–`272px`, белый фон `#FFFFFF`, `border-radius: 16px`, `border: 1px solid #E5E7EB`, мягкая тень как на Слайде 6):**
     - **Верхняя строка:** цветная точка (`8px`, `background: doc.status_color`) + `doc.status_name` (или `"На подпись"` для `17010`/`17015`) слева; кнопка-звёздочка избранного `★` / `☆` справа (`click` останавливает всплытие и вызывает `toggleFavorite`).
     - **Сумма (крупно и жирно):** `1 450,00 BYN` (`font-weight: 700; font-size: 16px; color: #111827`).
     - **Подпись типа и контрагента:**
       - `doc.payment_type_label` (например, *«Платеж юридическому лицу»*, серый `#6B7280`, `12px`)
       - `doc.counterparty_name` (жирнее `#1F2937`, `13px`) и `На счёт: {{ doc.counterparty_account_masked }}` (`11px`, `#6B7280`).
     - **Индикатор ошибки при `17050 Отклонен`:** компактная красная строка с `business_description`.
     - **Футер карточки:** `№ {{ doc.doc_number }} · {{ doc.doc_date }}` слева и подсказка действия `Открыть ›` в акцентном `#21a038` справа.

---

## 3. Шторка детального просмотра и действий (`document-detail-sheet`, Слайд 6 правый экран)

Клик по любой карточке `.doc-card` открывает модальную нижнюю шторку поверх чата:

1. **Шапка шторки:**
   - Drag-handle (`36px × 4px`, `#D1D5DB`) по центру.
   - Бейдж статуса (цветная точка + `status_name`, дата и № документа `PAYDOCBY`).
   - Крупная сумма `1 450,00 BYN` и контрагент + УНП.
2. **Блок полных реквизитов `PAYDOCBY`:**
   - Плательщик: счёт списания (IBAN), УНП плательщика.
   - Получатель: наименование, УНП, счёт зачисления (IBAN), банк и БИК.
   - Детали платежа: назначение платежа, очередность (`PAYMENT_URGENCY`), вид комиссий (`CHARGES_TYPE`), канал создания (`MOBILE_CLIENT`).
   - При статусе `17050` — выделенный блок причины отклонения (`business_description`).
3. **Меню действий «Действия» (вертикальный список с иконками, точно как на правом экране Слайда 6):**
   - Показываются только действия, допустимые для `status_id` и роли текущего пользователя (`allowed_actions`):
     - **Подписать и отправить** (`sign_and_send`) — выделена основным зелёным/акцентным действием; открывает существующий HITL `confirm-popup` (ввод 6-значного OTP / выбор `GOS_ECP` или `OTP_SMS`) -> вызывает `POST /api/v1/clients/{id}/documents/{docId}/sign`.
     - **Подписать** (`sign`) — аналогично для 1-й подписи ЮЛ (`17015`).
     - **Редактировать** (`edit`) — открывает компактное редактирование суммы/назначения прямо в шторке -> `PATCH /api/v1/clients/{id}/documents/{docId}`.
     - **Отклонить / Отозвать** (`reject` / `recall`) — запрос причины -> `POST /api/v1/clients/{id}/documents/{docId}/reject`.
     - **Повторить платёж** (`repeat`) — отправляет в чат контекстную команду повторения этого `docId` или создаёт черновик для подтверждения.
     - **Печатная форма** (`print_form`) — открывает/скачивает PDF-платёжку через `/api/bank/receipts/...` или `/api/v1/...`.
     - **Добавить в избранное / Убрать из избранного** (`toggle_favorite`) — `PATCH` `{ isFavorite }`.
   - Если у роли (`Accountant`/`Employee`) нет права подписи, вместо кнопки подписания отображается понятная плашка: *«Подписание доступно только руководителю или владельцу ИП»*.

---

## 4. Реактивная синхронизация состояния

После подтверждения подписания, отклонения, редактирования или смены `isFavorite` в шторке:
- `BankApiService` эмитит событие обновления документа;
- карточка в `ai-agent-modal` внутри слайдбара **мгновенно** обновляет `status_id`, `status_name`, `status_color`, `is_favorite` и `allowed_actions` без перезагрузки страницы;
- при подписании в историю чата добавляется системная строка подтверждения с `COMMON_COLUMNS_DOC_REFERENCE`.
