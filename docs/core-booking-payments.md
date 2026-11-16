# Oyna: ядро бронирования и оплаты — состояния, проводки, события, таблицы

Nov 16, 2026 · решения раздела F (F1–F22) внесены в текст; вторая проверка Fable учтена 15 ноября, решения F17–F22 добавлены 16 ноября.

> Источник истины для ядра бронирования и оплаты. Правила кода и границ модулей — в `CLAUDE.md`, этот файл — что именно делает ядро.

## Основа: кто чем владеет

У каждого решения один владелец: Bookings решает судьбу слота и владеет временем, Payments решает, принят ли платёж и собрана ли сумма, Matches решает, кто занимает место. Остальные модули узнают об этом из событий.

| Модуль | Владеет | Решает | Не знает |
| --- | --- | --- | --- |
| Bookings | слот, статус брони, hold, дедлайн сбора, конец периода | истёк ли hold, наступил ли дедлайн, отмена брони | игроков, места, отдельные платежи |
| Matches | матч, места, капитан, заявки, счёт | кому выдать место, положен ли возврат при выходе, когда счёт финален | способ оплаты, проводки |
| Payments | payables, платежи, сбор по брони, ledger, корпоративные лимиты | принят платёж или опоздал, собрана ли вся сумма, возвраты | правила матча |

Три правила, на которых держится всё остальное:

1. **Таймер — подсказка, состояние — истина.** Каждый таймер — durable scheduled message Wolverine. Обработчик делает условный `UPDATE ... WHERE status = ...` и ничего не делает, если строк 0.
2. **Платёж принят, если payable `Open` и `expires_at >= now` в момент обработки capture в Payments.** Таймеры Bookings и Matches срабатывают на `expires_at + 60 с`, пользователь видит `expires_at`. Запас закрывает гонку «оплатил на последней секунде».
3. **Бронь `Confirmed` тогда и только тогда, когда `collected_minor = target_minor`.** Счётчик меняется в той же транзакции, что и проводка, и защищён `CHECK`.

### Настройки платформы

Все значения задаёт админ. Настройки брони и места копируются в бронь или место при создании, поэтому смена настройки не трогает уже созданные матчи. Настройки входа по SMS, селфи и рейтинга (последние строки таблицы) ничего не копируют: они читаются в момент действия, а коэффициент K при пересчёте рейтинга записывается в `rating_changes.k_factor`.

| Настройка | Значение | Куда копируется / где используется |
| --- | --- | --- |
| `hold_minutes` | 10 | `bookings.hold_expires_at` |
| `seat_pay_minutes` | 10 | `seats.expires_at = min(now + 10 мин, collection_deadline)` |
| `collection_lead_hours`, `late_collection_minutes` | 3 ч, 30 мин | `collection_deadline = max(start − 3 ч, created + 30 мин)` (F1) |
| `deadline_reminder_minutes` | 30 | напоминание капитану о недоборе до дедлайна (F2) |
| `max_collecting_per_captain` | 2 | guard команды `HoldSlot` (F5) |
| `free_cancellation_hours` | 24 | `bookings.free_cancel_until = start − 24 ч` |
| `min_lead_minutes` | 60 | guard команды `HoldSlot` (F3) |
| `commission_bps` | 1000 | `bookings.commission_bps` |
| `timer_grace_seconds` | 60 | сдвиг таймеров hold и места |
| `score_timeout_hours`, `no_result_hours` | 24 ч, 72 ч | таймеры счёта в Matches (F7) |
| `payout_delay_hours` | 48 | выплата владельцу не раньше конца матча + 48 ч (F13) |
| `otp_ttl_minutes`, `otp_max_attempts` | 5, 5 | время жизни и попытки на один код (F22) |
| `otp_resend_seconds` | 60, 120, 300 | интервалы повторной отправки |
| `otp_per_phone_hour`, `otp_per_phone_day` | 5, 10 | лимит SMS на номер |
| `otp_per_device_hour`, `otp_per_device_day`, `otp_devices_per_day` | 5, 10, 3 | лимит на устройство |
| `otp_per_ip_hour`, `otp_per_ip_day` | 20, 100 | мягкий лимит, при превышении CAPTCHA |
| `login_block_minutes` | 30, 120, 1440 | блок входа за неверные попытки (10 за час) |
| `sms_daily_budget`, `sms_confirm_rate_alert` | задаёт админ, 50% | аварийный стоп и оповещение |
| `allowed_mobile_prefixes` | 010, 050, 051, 055, 060, 070, 077, 099 | отправка только на эти префиксы +994 |
| `phone_change_cooldown_days`, `phone_change_cancel_hours` | 30, 24 | смена номера (F22) |
| `dormant_account_days` | 90 | проверка «это вы?» на новом устройстве (F22) |
| `selfie_retake_lock_hours` | 2 | запрет пересъёмки перед матчем (F20) |
| `rating_start_rare`, `_regular`, `_club` | 1100, 1200, 1300 | стартовый рейтинг (F21) |
| `rating_k_new`, `rating_k_regular`, `rating_new_matches` | 48, 24, 10 | скорость изменения (F21) |
| `rating_newbie_tolerance`, `max_newbies_per_open_match` | 100, 2 | допуск новичка в открытых матчах (F21) |

### Таймеры

| Таймер | Модуль | Срабатывает | Переход |
| --- | --- | --- | --- |
| `HoldExpired` | Bookings | `hold_expires_at + 60 с` | T3 |
| `CollectionReminder` | Bookings | `collection_deadline − 30 мин` | переход нет; если сбор не полон, push капитану «не хватает N AZN» |
| `CollectionDeadline` | Bookings | `collection_deadline + 60 с` | T5 |
| `BookingEnded` | Bookings | конец периода | T8 |
| `SeatExpired` | Matches | `seats.expires_at + 60 с` | S3 |
| `ScoreTimeout` | Matches | первый счёт + 24 ч | счёт финален |
| `NoResult` | Matches | конец матча + 72 ч | результата нет, рейтинг не меняется |

## A. Машина состояний

Состояний два набора: бронь в Bookings (6 состояний, 9 переходов) и место в Matches (7 состояний, 12 переходов: S1–S9, S11–S13). Статус матча (`Draft`, `Active`, `Finished`, `Cancelled`) выводится из них и своей логики не имеет.

### A1. Бронь (Bookings)

```mermaid
stateDiagram-v2
    [*] --> Held: T1 HoldSlot
    Held --> Collecting: T2 доля создателя оплачена
    Held --> Expired: T3 hold истёк
    Collecting --> Confirmed: T4 собрана вся сумма (в т.ч. доплатой капитана)
    Held --> Confirmed: T4 платёж Bundle покрыл всю цену
    Collecting --> Cancelled: T5 дедлайн, сумма не собрана
    Confirmed --> Collecting: T7 место возвращено до дедлайна
    Confirmed --> Cancelled: T7 возврат после дедлайна
    Confirmed --> Completed: T8 конец периода
    Collecting --> Cancelled: T9 капитан / T10 владелец
    Confirmed --> Cancelled: T9 капитан / T10 владелец
    Held --> Cancelled: T10 владелец
    Expired --> [*]
    Cancelled --> [*]
    Completed --> [*]
```

| № | Переход | Модуль и триггер | Guard | Деньги |
| --- | --- | --- | --- | --- |
| T1 | — → `Held` | Bookings, команда `HoldSlot` | exclusion constraint по слоту; у игрока нет другой брони в `Held`; у игрока меньше `max_collecting_per_captain` броней в `Held` или `Collecting` (под `pg_advisory_xact_lock` по игроку); до начала не меньше `min_lead_minutes` | Движения нет. Payments по `SlotHeldV1` заводит сбор с `target = цена` |
| T2 | `Held` → `Collecting` | Bookings, событие `PaymentCapturedV1` с `Purpose = SeatShare` (место капитана) или `Purpose = Bundle` (F17) | `status = Held` | Доля создателя (при `Bundle` — его доля и все выбранные места) уже в escrow (проводка 1, при корпоративной оплате 2) |
| T3 | `Held` → `Expired` | Bookings, таймер `HoldExpired` или команда `ReleaseHold` | `status = Held` | Ничего не собрано. Опоздавший платёж возвращается (проводка 10) |
| T4 | `Held` или `Collecting` → `Confirmed` | Bookings, событие `CollectionCompletedV1` | `status IN ('Held', 'Collecting')` | Проводок нет. Инвариант: escrow брони = цена |
| T5 | `Collecting` → `Cancelled (CollectionFailed)` | Bookings, таймер `CollectionDeadline` | `status = Collecting` | Возврат каждого принятого платежа (проводка 3) |
| T7 | `Confirmed` → `Collecting` или `Cancelled (CollectionFailed)` | Bookings, событие `CollectionReopenedV1` | `status = Confirmed`. До `collection_deadline` → `Collecting`. Позже (возврат прошёл по устаревшей копии статуса или после `SeatPaymentRejectedV1`) → `Cancelled (CollectionFailed)` | Возврат вышедшему уже проведён (проводка 3). При отмене — возврат остальным, как в T5 |
| T8 | `Confirmed` → `Completed` | Bookings, таймер `BookingEnded` | `status = Confirmed` | Расчёт: escrow → владелец и комиссия (проводка 7). Payments проводит расчёт только при `collected = target`; иначе алерт и ручной разбор |
| T9 | `Collecting`, `Confirmed` → `Cancelled (ByCaptain)` | Matches проверяет капитана и публикует `MatchCancelledByCaptainV1`; Bookings меняет статус | в `Collecting` всегда; в `Confirmed` только при `now < free_cancel_until`, позже — только передача капитанства (F4) | Полный возврат всем (проводка 3 на каждый платёж) |
| T10 | любое нетерминальное → `Cancelled (ByOwner` или `ByAdmin)` | Bookings, команда владельца (отмена или блокировка времени) или админа | поле принадлежит владельцу | Полный возврат всем, правило 24 ч не применяется |

Перехода T6 больше нет: окно доплаты убрано (F2). Номера остальных переходов сохранены, чтобы ссылки в разделах B–E не съехали.

Три пояснения к таблице:

- **Отмена побеждает.** Если `CollectionCompletedV1` пришло к уже отменённой брони, Bookings его игнорирует. Payments по `BookingCancelledV1` закрывает сбор и возвращает все платежи, включая последний.
- **Блокировка времени владельцем** — команда Bookings: в одной транзакции отменяет пересекающиеся брони (T10) и вставляет строку `kind = OwnerBlock`. Тот же exclusion constraint защищает оба случая.
- **Полностью оплаченный матч** (`cover_count = capacity − 1`, F17) подтверждается сразу. Платёж `Bundle` покрывает всю цену, и события `PaymentCapturedV1` (T2) и `CollectionCompletedV1` (T4) уходят из одной транзакции Payments, поэтому порядок их прихода не гарантирован. Если `CollectionCompletedV1` пришло к брони в `Held`, Bookings переводит её `Held` → `Confirmed` напрямую; опоздавшее после этого `PaymentCapturedV1` для T2 безвредно: guard `status = Held` не выполнен, событие игнорируется. `collection_deadline` у такой брони остаётся в строке, но таймер `CollectionDeadline` ничего не делает при `status ≠ Collecting`. Бронь не входит в лимит `max_collecting_per_captain`, потому что считаются только `Held` и `Collecting`.

### A2. Место (Matches)

```mermaid
stateDiagram-v2
    [*] --> Reserved: S1 место выдано
    Reserved --> Paid: S2 платёж принят
    Reserved --> Expired: S3 время на оплату вышло
    Paid --> Released: S4 выход с возвратом
    Paid --> Vacated: S5 выход позже 24 ч
    [*] --> Reserved: S6 капитан доплачивает свободные места
    Reserved --> Covered: S6 доплата принята
    Covered --> Covered: S9 капитан вписал игрока или приглашённый занял место
    Covered --> Covered: S12 приглашённый вышел
    Covered --> Released: S13 капитан освободил
    Paid --> Released: S11 капитан удалил, возврат
    Paid --> Vacated: S11 капитан удалил позже 24 ч
    Vacated --> Resold: S7 замена оплатила
    Covered --> Resold: S7 замена оплатила
    Reserved --> Released: S8 бронь отменена
    Vacated --> Released: S8 бронь отменена
    Covered --> Released: S8 бронь отменена
    Paid --> Released: S8 бронь отменена
```

| № | Переход | Модуль и триггер | Guard | Деньги |
| --- | --- | --- | --- | --- |
| S1 | — → `Reserved` | Matches, команды `CreateMatch` (место 1 капитана, при `cover_count > 0` вместе с оплачиваемыми местами, F17), `ApproveJoinRequest`, `JoinMatch`, `AcceptInvite` | бронь `Held` (только `CreateMatch`: место капитана и места `Bundle` создаются вместе с бронью) или `Collecting` / `Confirmed` (остальные входы; `Confirmed` — только если есть место `Vacated` или `Covered` без игрока); рейтинг в диапазоне; у игрока нет активного места; есть свободный `seat_no` (под блокировкой строки матча) | Движения нет. Payments по `SeatReservedV1` создаёт payable; при `CreateMatch` с `cover_count > 0` вместо этого `BundleSeatsReservedV1` и один payable `Bundle` |
| S2 | `Reserved` → `Paid` | Matches, событие `PaymentCapturedV1` (`SeatShare`; для места капитана при `Bundle` см. S6) | `status = Reserved`; иначе `SeatPaymentRejectedV1` | Проводка 1 или 2 уже сделана |
| S3 | `Reserved` → `Expired` | Matches, таймер `SeatExpired` | `status = Reserved` и `expires_at <= now` | Движения нет. Payable закрыт |
| S4 | `Paid` → `Released` | Matches, команда `LeaveMatch` | не капитан; бронь `Collecting` (статус читается через `IBookingsQueries`, не из копии) ИЛИ `now < free_cancel_until` | Возврат сразу (проводка 3). Если бронь была `Confirmed`, срабатывает T7 |
| S5 | `Paid` → `Vacated` | Matches, команда `LeaveMatch` | не капитан; бронь `Confirmed` и `now >= free_cancel_until` | Деньги остаются в escrow. Место открыто для замены |
| S6 | — → `Reserved (TopUp)` → `Covered` | Matches, команда капитана `CoverFreeSeats`, затем событие `PaymentCapturedV1` с `Purpose = TopUp` | бронь `Collecting`, до дедлайна; все свободные `seat_no` резервируются за капитаном одной операцией: `player_id = NULL`, `payer_id = капитан`, `expires_at = min(now + 10 мин, collection_deadline)`. Чужие места `Reserved` капитан не перехватывает: у принятого игрока 10 минут на оплату, потом место освобождается (S3) и его можно доплатить (F15) | Один payable на все эти места, сумма = сумма их долей. После оплаты места `Covered` (проводка 4). Вторая половина S6 выполняется и при создании матча (F17): `PaymentCapturedV1` с `Purpose = Bundle` и `SeatIds[]` в одной транзакции переводит место 1 `Reserved` → `Paid` (S2), остальные `Reserved` → `Covered`; если бронь не `Held` (hold истёк раньше платежа), действует обычная ветка опоздавшего платежа (проводка 10, возврат) |
| S7 | `Vacated` или `Covered` без игрока (`player_id IS NULL`) → `Resold` | Matches, событие `PaymentRefundedV1` с `Reason = Resold` | заменяющее место оплачено | Обмен в одной транзакции Payments (проводка 5): новый платит, прежнему возврат |
| S8 | любое активное → `Released` | Matches, события `BookingCancelledV1`, `BookingExpiredV1` | — | Возврат делает Payments по событию брони |
| S11 | `Paid` → `Released` или `Vacated` | Matches, команда капитана `RemovePlayer` | удаляемый не капитан; guard и деньги те же, что у S4 и S5 | Как при выходе: во время сбора или до `free_cancel_until` возврат сразу, позже — только если место перепродано (S7). Удалением нельзя обойти правило 24 ч (F16). `SeatReleasedV1.Reason = Removed`. Место `Reserved` удаляется без денег (как S3); вписанного на `Covered` (капитаном или по ссылке) капитан снимает обратно в `Covered` без игрока: деньги не двигаются, билет отзывается событием `SeatUnassignedV1` |
| S9 | `Covered` без игрока → `Covered` с игроком | Matches, команда капитана `AssignCoveredSeat` **или** команда приглашённого по ссылке `ClaimCoveredSeat` (F18) | место `Covered` с `player_id IS NULL`, оплаченное капитаном (доплатой или при создании матча); у игрока нет активного места (`ux_seats_player`); до начала матча. Для `ClaimCoveredSeat` дополнительно: бронь `Collecting` или `Confirmed`; ссылка действует (не отозвана, не истекла); свободное место выбирается под `SELECT ... FOR UPDATE` строки матча, наименьший `seat_no`; рейтинговый фильтр открытого матча на такие места не действует. Если капитан включил «после моего подтверждения» (`invites.requires_approval`), `ClaimCoveredSeat` создаёт заявку `CoveredSeatClaim`, а S9 выполняет капитан после одобрения | Движения нет. `SeatAssignedV1` с `Source = Link` (по ссылке) или `Source = Captain` (капитан вписал или одобрил заявку), Access выпускает билет (F10, F20) |
| S12 | `Covered` с игроком → `Covered` без игрока | Matches, команда приглашённого `LeaveCoveredSeat` | место `Covered` с этим `player_id`; до начала матча | Деньги не двигаются: место остаётся оплаченным капитаном. Билет отзывается (`SeatUnassignedV1`). Возврата приглашённому нет, он не платил |
| S13 | `Covered` без игрока → `Released` | Matches, команда капитана `ReleaseCoveredSeat` (можно освободить несколько мест одним действием) | как у S4: бронь `Collecting` или `now < free_cancel_until` | Возврат капитану сразу (проводка 3, `SeatReleasedV1.Reason = CoveredReleased`). Если бронь была `Confirmed`, срабатывает T7. Позже `free_cancel_until` освободить место нельзя, оно остаётся доступным для S7 (перепродажа) |

Правила места, которые не видны в таблице:

- **Срок оплаты.** Место капитана: `expires_at = hold_expires_at`. Обычное место: `min(now + 10 мин, collection_deadline)`. Замена в подтверждённом матче: `min(now + 10 мин, начало матча)`.
- **Сумма места** задана номером: `amount = Split(price, capacity)[seat_no − 1]`. Лишние qəpik при неровном делении достаются местам с меньшими номерами, начиная с капитана. Сумма мест всегда равна цене.
- **Замена** — новая строка `Reserved` с тем же `seat_no` и `replaces_seat_id`. Прежняя строка остаётся `Vacated` или `Covered`, пока замена не оплатит.
- **Капитан** не может выполнить S4 или S5. Либо `TransferCaptaincy` игроку с местом `Paid` и затем обычный выход, либо `CancelMatch` (T9).
- **Доплата не устаревает:** капитан платит не «остаток суммы», а конкретные свободные номера мест, которые на 10 минут закреплены за ним. Другие игроки в это время могут оплачивать свои уже выданные места, сумма от этого не меняется. Когда сбор полон, оставшиеся `Reserved` гасит их собственный таймер (S3).
- **Капитанов два при делении на стороны:** сторона A — капитан матча, капитана стороны B назначает капитан матча на экране деления (по умолчанию первый в списке стороны B) (F6).

## B. Sequence-диаграммы

Во всех шести сценариях закрашенная стрелка — синхронный HTTP-вызов, открытая — интеграционное событие через outbox. Команды между модулями — только событиями; чтение — через read-only фасады (`I{Module}Queries`), например guard'ы возврата читают статус брони у Bookings. Диаграммы проверены парсером Mermaid 11.

Клиент иногда обгоняет событие: получил `seatId` от Matches и сразу платит, а payable в Payments ещё не создан. В этом случае модуль отвечает 409 с кодом `Payments.PayableNotReady` (или `Matches.BookingNotReady`), клиент повторяет до трёх раз с паузой 300 мс.

### B1. Создание матча и сбор до Confirmed

Бронь подтверждается в момент, когда Payments видит `collected = target`; Bookings только реагирует на это событие. Диаграмма показывает `cover_count = 0`; создание матча с оплатой мест (`cover_count > 0`, F17) — в B1b.

```mermaid
sequenceDiagram
    autonumber
    participant App as App (капитан)
    participant B as Bookings
    participant M as Matches
    participant P as Payments
    participant PSP
    App->>B: POST /bookings/holds (fieldId, period, requestId)
    Note over B: INSERT Held, exclusion constraint
    B-->>App: 201 bookingId, price 6000, holdExpiresAt
    B-)M: SlotHeldV1
    B-)P: SlotHeldV1
    Note over P: сбор target 6000, collected 0
    App->>M: POST /matches (bookingId, capacity 10, тип)
    Note over M: матч Draft, место 1 Reserved 600, expires = holdExpiresAt
    M-->>App: 201 matchId, seatId
    M-)P: SeatReservedV1
    Note over P: payable Open 600
    App->>P: POST /payments (payableId, card, requestId)
    P->>PSP: создать платёж, idempotency key = paymentId
    P-->>App: 202 paymentId, ссылка на оплату
    PSP-)P: webhook captured
    Note over P: одна транзакция, payable Open и не истёк, проводка 1, collected 600
    P-)M: PaymentCapturedV1
    Note over M: S2 место 1 Paid, матч Active
    P-)B: PaymentCapturedV1
    Note over B: T2 Held → Collecting
    loop игроки 2..10 до дедлайна
        App->>M: войти в матч
        M-)P: SeatReservedV1
        App->>P: оплатить долю 600
        P-)M: PaymentCapturedV1
    end
    Note over P: collected 6000 = target
    P-)B: CollectionCompletedV1
    Note over B: T4 Collecting → Confirmed
    B-)M: BookingConfirmedV1
    Note over M: копия статуса брони, билеты активны в Access
```

### B1b. Создание матча с оплатой мест (F17)

Капитан платит за свою долю и за `cover_count` других мест одним платежом. В примере поле 6000 q, 10 мест, `cover_count = 3`: payable `Bundle` на 2400 q (место 1 и три места без игрока). Если `cover_count = capacity − 1`, тем же платежом собирается вся цена, и бронь подтверждается сразу (T4 из `Held`).

```mermaid
sequenceDiagram
    autonumber
    participant App as App (капитан)
    participant B as Bookings
    participant M as Matches
    participant P as Payments
    participant PSP
    App->>B: POST /bookings/holds (fieldId, period, requestId)
    B-->>App: 201 bookingId, price 6000, holdExpiresAt
    B-)M: SlotHeldV1
    B-)P: SlotHeldV1
    Note over P: сбор target 6000, collected 0
    App->>M: POST /matches (bookingId, capacity 10, cover_count 3)
    Note over M: матч Draft, место 1 (SeatShare) и места 2–4 (TopUp, без игрока) Reserved, expires = holdExpiresAt
    M-->>App: 201 matchId, bundleId, сумма 2400
    M-)P: BundleSeatsReservedV1 (BundleId, Seats[] по 600)
    Note over P: один payable Bundle 2400 и строки payable_seats по четырём местам
    App->>P: POST /payments (payableId = bundleId, card, requestId)
    P->>PSP: создать платёж 2400, idempotency key = paymentId
    P-->>App: 202 paymentId, ссылка на оплату
    alt платёж принят до hold_expires_at
        PSP-)P: webhook captured
        Note over P: одна транзакция, payable Open и не истёк, проводка 1 на 2400, collected 2400
        P-)M: PaymentCapturedV1 (Bundle, SeatIds[])
        P-)B: PaymentCapturedV1 (Bundle)
        Note over M: S2 место 1 Paid, S6 места 2–4 Covered, матч Active
        Note over B: T2 Held → Collecting
        opt cover_count = capacity − 1, collected = target
            P-)B: CollectionCompletedV1
            Note over B: T4 Held или Collecting → Confirmed, порядок с T2 не важен
            B-)M: BookingConfirmedV1
        end
    else платёж пришёл после hold_expires_at
        PSP-)P: webhook captured
        Note over P: payable не Open или истёк, платёж CapturedLate, проводка 10, места и collected не тронуты
        P->>PSP: refund 2400, ключ late-{paymentId}
        Note over B: таймер HoldExpired на hold_expires_at + 60 с, T3 Held → Expired
        B-)M: BookingExpiredV1
        Note over M: S8 все места Released, матч Cancelled
        B-)P: BookingExpiredV1
        Note over P: сбор и payable Bundle Closed
    end
```

### B2. Вход в открытый матч по заявке и 10 минут на оплату

Место резервируется при одобрении, а не при подаче заявки, поэтому неодобренные заявки не занимают места.

```mermaid
sequenceDiagram
    autonumber
    participant Pl as App (игрок)
    participant Cap as App (капитан)
    participant M as Matches
    participant P as Payments
    participant PSP
    Pl->>M: POST /matches/{id}/join-requests
    Note over M: guard рейтинг в диапазоне, нет активного места
    M-->>Pl: 201 заявка Pending
    Cap->>M: POST /join-requests/{id}/approve
    Note over M: блокировка строки матча, свободный seat_no
    Note over M: S1 место Reserved, expires = min(now + 10 мин, дедлайн)
    M-->>Cap: 204
    M-)P: SeatReservedV1
    Note over P: payable Open с тем же expires
    alt оплатил за 10 минут
        Pl->>P: POST /payments (payableId, requestId)
        P->>PSP: платёж 600
        PSP-)P: webhook captured
        Note over P: payable → Paid, проводка 1, collected + 600
        P-)M: PaymentCapturedV1
        Note over M: S2 Reserved → Paid, SeatPaidV1 для Access
    else не оплатил
        Note over M: таймер SeatExpired на expires + 60 с, guard status = Reserved
        Note over M: S3 Reserved → Expired, seat_no снова свободен
        M-)P: SeatReleasedV1 (Expired)
        Note over P: payable → Closed
    end
```

### B3. Доплата капитана до дедлайна или автоотмена

Окна доплаты после дедлайна нет (F2): капитан доплачивает в любой момент сбора, на дедлайне несобранная бронь отменяется. За 30 минут до дедлайна, если сбор не полон, капитан получает push «не хватает 1800 q». В примере оплачено 7 мест из 10 (4200 q). Если часть мест оплачена платежом `TopUp` или `Bundle`, платёж один, а при отмене возвраты идут по его местам частями (E3, `payable_seats`).

```mermaid
sequenceDiagram
    autonumber
    participant Cap as App (капитан)
    participant B as Bookings
    participant M as Matches
    participant P as Payments
    participant PSP
    Note over B: таймер CollectionReminder (дедлайн − 30 мин), сбор не полон → push капитану
    alt капитан доплачивает до дедлайна
        Cap->>M: POST /matches/{id}/cover-free-seats (requestId)
        Note over M: блокировка строки матча, свободные номера 8, 9, 10
        Note over M: S6 три места Reserved (TopUp), payer = капитан, expires = min(now + 10 мин, дедлайн)
        M-)P: TopUpSeatsReservedV1 (SeatIds, AmountMinor 1800)
        Note over P: один payable TopUp 1800 и строки payable_seats по местам 8, 9, 10 (по 600)
        Cap->>P: POST /payments (payable TopUp, requestId)
        P->>PSP: платёж 1800
        PSP-)P: webhook captured
        Note over P: проводка 4, collected 6000 = target
        P-)B: CollectionCompletedV1
        Note over B: T4 Collecting → Confirmed
        P-)M: PaymentCapturedV1 (TopUp, SeatIds)
        Note over M: S6 три места Covered
    else дедлайн наступил, сумма не собрана
        Note over B: таймер CollectionDeadline, guard status = Collecting
        Note over B: T5 Collecting → Cancelled (CollectionFailed)
        B-)P: BookingCancelledV1
        Note over P: сбор Closed, возврат каждого платежа, проводка 3
        P->>PSP: refund × 7
        P-)M: PaymentRefundedV1 × 7
        B-)M: BookingCancelledV1
        Note over M: S8 места Released, матч Cancelled
    end
```

### B4. Поздний платёж после истечения

Опоздавшие деньги не попадают в escrow брони: Payments проводит приход и обязательство вернуть одной транзакцией. Та же ветка работает, когда бронь уже `Expired` или `Cancelled`: сбор закрыт, payable закрыт.

```mermaid
sequenceDiagram
    autonumber
    participant Pl as App (игрок)
    participant M as Matches
    participant P as Payments
    participant PSP
    Pl->>P: POST /payments (payableId) на 9-й минуте
    P->>PSP: платёж 600
    Note over Pl,PSP: 3-D Secure занял 3 минуты, expires_at прошёл
    Note over M: таймер SeatExpired, S3 место Expired
    M-)P: SeatReleasedV1 (Expired)
    Note over P: payable → Closed
    PSP-)P: webhook captured
    Note over P: UPDATE payable WHERE status = Open AND expires_at >= now, 0 строк
    Note over P: платёж CapturedLate, проводка 10, escrow и collected не тронуты
    P->>PSP: refund 600, ключ late-{paymentId}
    P-)Pl: PaymentRejectedV1 (Late) через Notifications
    PSP-)P: webhook refunded
    Note over P: проводка 3b, refunds_in_transit = 0
    opt редкая гонка: Payments принял, а место уже не Reserved
        P-)M: PaymentCapturedV1
        Note over M: status ≠ Reserved
        M-)P: SeatPaymentRejectedV1
        Note over P: возврат по ключу seat-{seatId}:{paymentId}, проводка 3, collected − 600
    end
```

### B5. Игрок выходит меньше чем за 24 часа, место занимает другой

Платёж нового игрока и возврат прежнему — одна транзакция ledger, поэтому `collected` не меняется и бронь ни на миг не перестаёт быть `Confirmed`. Если до начала матча замена не нашлась, место остаётся `Vacated`, а деньги уходят в расчёт с владельцем.

```mermaid
sequenceDiagram
    autonumber
    participant X as App (игрок X)
    participant Y as App (игрок Y)
    participant M as Matches
    participant P as Payments
    participant PSP
    participant A as Access
    X->>M: POST /matches/{id}/leave
    Note over M: guard бронь Confirmed и now >= free_cancel_until
    Note over M: S5 место X Paid → Vacated
    M-->>X: 200 возврат только при замене
    M-)A: SeatVacatedV1
    Note over A: билет X отозван
    Y->>M: войти в матч
    Note over M: S1 новое место Reserved, тот же seat_no, replaces_seat_id = место X
    M-)P: SeatReservedV1 (ReplacesSeatId)
    Note over P: payable Open, replaces = платёж X
    Y->>P: POST /payments (payableId, requestId)
    P->>PSP: платёж 600
    PSP-)P: webhook captured
    Note over P: одна транзакция, проводка 5, Y 600 в escrow, X 600 из escrow
    Note over P: collected не меняется, бронь остаётся Confirmed
    P->>PSP: refund 600 игроку X
    P-)M: PaymentRefundedV1 (X, Resold)
    P-)M: PaymentCapturedV1 (Y)
    Note over M: S7 место X → Resold, затем S2 место Y → Paid
    M-)A: SeatPaidV1 (Y)
    Note over A: билет Y выпущен
```

Порядок двух событий от Payments не гарантирован. Обработчик того, что пришло первым, делает оба перехода в одной транзакции (сначала X, потом Y: этого требует уникальный индекс), второй обработчик видит готовое состояние и ничего не делает.

### B6. Счёт, спор, рейтинг

Рейтинг меняется один раз, по событию `MatchResultFinalizedV1`, каким бы путём счёт ни стал финальным. Расчёт с владельцем от счёта не зависит.

Два правила из F7: счёт принимается только от капитана стороны, чей вход на поле подтверждён (`CheckInConfirmedV1`, копия в Matches); если за 72 ч после матча счёт не ввёл никто, результат `NoResult` и рейтинг не меняется.

Правило из F21: рейтинг меняется только у вошедших по QR (`CheckInConfirmedV1` с `Method = Qr`) и только если в составах вошедших поровну; иначе не меняется ни у кого. Матч `NoResult` не идёт в счёт первых десяти. Коэффициент K равен `rating_k_new` для первых `rating_new_matches` рейтинговых матчей игрока, затем `rating_k_regular`, и записывается в `rating_changes.k_factor`.

```mermaid
sequenceDiagram
    autonumber
    participant CA as Капитан A
    participant CB as Капитан B
    participant Adm as Админ
    participant B as Bookings
    participant M as Matches
    participant P as Payments
    participant R as Players
    Note over B: таймер BookingEnded, T8 Confirmed → Completed
    B-)P: BookingCompletedV1
    Note over P: расчёт, проводка 7
    B-)M: BookingCompletedV1
    Note over M: матч Finished, результат AwaitingScores
    CA->>M: POST /matches/{id}/score 5-3
    Note over M: OneSubmitted, таймер ScoreTimeout через 24 ч
    alt B ввёл тот же счёт
        CB->>M: POST /matches/{id}/score 5-3
        Note over M: Final (Agreed)
    else B ввёл другой счёт
        CB->>M: POST /matches/{id}/score 4-4
        Note over M: Disputed
        Adm->>M: POST /matches/{id}/result/resolve 5-3
        Note over M: Final (Admin)
    else B молчит 24 ч
        Note over M: таймер, guard status = OneSubmitted, Final (Timeout)
    end
    M-)R: MatchResultFinalizedV1
    Note over R: считает только вошедших по QR и только при равном числе вошедших в составах, иначе рейтинг не меняется, одна транзакция, rating_changes UNIQUE (player_id, match_id), K в k_factor
    R-)M: PlayerRatingChangedV1
    Note over M: копия рейтинга для фильтра открытых матчей
```

## C. Ledger

Ledger — двойная запись в Payments, суммы в целых qəpik (`bigint`). В примере ниже каждая транзакция сбалансирована, а итог сходится: escrow брони после расчёта равен 0, владелец получает 5400 q, платформа 600 q. Цифры проверены скриптом.

### C1. Счета

| Счёт | Тип | Разрез | Что лежит |
| --- | --- | --- | --- |
| `psp_clearing` | актив | — | деньги, принятые провайдером и ещё не перечисленные платформе |
| `bank` | актив | — | расчётный счёт платформы |
| `escrow` | обязательство | бронь | деньги игроков до расчёта матча |
| `company_balance` | обязательство | компания | корпоративный баланс |
| `refunds_in_transit` | обязательство | — | возврат решён, провайдер ещё не подтвердил |
| `owner_payable` | обязательство | владелец | к выплате владельцу |
| `owner_frozen` | обязательство | владелец | заморожено спором, в выплату не попадает |
| `commission_revenue` | доход | — | комиссия платформы |

Опционально: счёт расходов `psp_fees` для комиссии провайдера. Счёт `refunds_in_transit` можно убрать и кредитовать `psp_clearing` сразу, но тогда пропадает простой сигнал «возврат завис»: ненулевой остаток старше часа.

### C2. Правила

- Записи только добавляются. В каждой транзакции сумма дебетов равна сумме кредитов.
- У каждой транзакции уникальный `idempotency_key`: `capture:{paymentId}`, `refund:{refundKey}`, `settle:{bookingId}`, `payout:{payoutId}`, `freeze:{disputeId}`.
- Возврат ссылается на исходный платёж и идёт тем же способом: карта на карту, корпоративный платёж на баланс компании. Платёж за одно место возвращается целиком. Платёж за несколько мест (`TopUp`, `Bundle`) возвращается частичными возвратами по местам: сумма каждого берётся из `payments.payable_seats`, а не из события, сумма всех возвратов по платежу не больше суммы платежа (`ck_refunded`) и при отмене брони равна ей. Лишнего против списанного не возвращается никогда.
- Комиссия считается один раз при расчёте, от цены брони: `commission = (price * bps + 5000) / 10000`, `owner = price - commission`.
- Доли мест: `q = price / n`, `r = price % n`, первые `r` мест платят `q + 1`. Для 70 AZN на 9 игроков: места 1–7 платят 778 q, места 8–9 платят 777 q, всего 7000 q.

### C3. Пример: поле 60 AZN, 10 мест, комиссия 10%

Цена 6000 q, место 600 q, комиссия 600 q, владельцу 5400 q. Ход событий: капитан P1 и игроки P2–P6 платят картой, P7 платит с баланса компании K, P8 платит картой и выходит во время сбора. До дедлайна оплачено 7 мест, капитан доплачивает за 3. Позже P9 занимает одно из этих мест. Матч сыгран.

| № | Операция | Дебет | Кредит | Сумма, q | escrow брони после, q |
| --- | --- | --- | --- | --- | --- |
| 0 | Компания K пополнила баланс заранее | `bank` | `company_balance:K` | 10000 | 0 |
| 1 | Доля картой: P1–P6, шесть транзакций | `psp_clearing` | `escrow:B` | 600 × 6 | 3600 |
| 2 | Доля с корпоративного баланса: P7 | `company_balance:K` | `escrow:B` | 600 | 4200 |
| 1 | Доля картой: P8 | `psp_clearing` | `escrow:B` | 600 | 4800 |
| 3a | Возврат решён: P8 вышел во время сбора | `escrow:B` | `refunds_in_transit` | 600 | 4200 |
| 3b | Возврат подтверждён провайдером | `refunds_in_transit` | `psp_clearing` | 600 | 4200 |
| 4 | Доплата капитана до дедлайна | `psp_clearing` | `escrow:B` | 1800 | 6000 |
| 6 | Матч подтверждён | — | — | 0 | 6000 |
| 5 | Замена: P9 платит за место `Covered`, капитану возврат; одна транзакция | `psp_clearing` 600; `escrow:B` 600 | `escrow:B` 600; `refunds_in_transit` 600 | 1200 | 6000 |
| 3b | Возврат капитану подтверждён | `refunds_in_transit` | `psp_clearing` | 600 | 6000 |
| 7 | Расчёт после матча вместе с комиссией | `escrow:B` 6000 | `owner_payable:O` 5400; `commission_revenue` 600 | 6000 | 0 |
| — | Провайдер перечислил деньги на счёт (опционально, можно раз в день одной суммой) | `bank` | `psp_clearing` | 5400 | 0 |
| 8 | Выплата владельцу | `owner_payable:O` | `bank` | 5400 | 0 |

Почему у строки 6 нет проводки: `Confirmed` обратим (T7, T9, T10), деньги всё ещё принадлежат игрокам. Подтверждение — это проверка инварианта `escrow:B = 6000`, а обязательство перед владельцем и комиссия появляются только на T8.

Остатки после выплаты:

| Счёт | Остаток, q |
| --- | --- |
| `bank` | 10000 |
| `psp_clearing`, `escrow:B`, `refunds_in_transit`, `owner_payable:O` | 0 |
| `company_balance:K` | 9400 |
| `commission_revenue` | 600 |

Активы 10000 = обязательства 9400 + доход 600.

### C4. Проводки вне основного пути

| № | Операция | Дебет | Кредит | Сумма, q |
| --- | --- | --- | --- | --- |
| 3c | Возврат корпоративной доли, без провайдера | `escrow:B` | `company_balance:K` | 600 |
| 9 | Заморозка спора: после расчёта, до выплаты | `owner_payable:O` | `owner_frozen:O` | 5400 |
| 9a | Спор в пользу владельца | `owner_frozen:O` | `owner_payable:O` | 5400 |
| 9b | Спор в пользу игроков, полный возврат | `owner_frozen:O` 5400; `commission_revenue` 600 | `refunds_in_transit` 5400; `company_balance:K` 600 | 6000 |
| 10 | Поздний платёж: приход и обязательство вернуть, затем 3b | `psp_clearing` | `refunds_in_transit` | 600 |

В строке 9b возврат распределяется по тем, кто в итоге заплатил: капитан 1800 (своя доля и два оставшихся места `Covered`), P2–P6 3000, P9 600 — на карты; P7 600 — на баланс компании.

### C5. Корпоративный платёж: что ещё меняется в той же транзакции

Провайдера нет, поэтому платёж проходит синхронно и резерв не нужен. Порядок строго такой, чтобы не было взаимных блокировок:

1. Payable: `Open` и не истёк → `Paid`.
2. Лимит сотрудника: `spent_minor + 600 <= limit_minor`, иначе откат и `Payments.EmployeeLimitExceeded`.
3. Баланс компании: `balance_minor >= 600`, иначе откат и `Payments.CompanyBalanceInsufficient`.
4. Проводка 2 и `collected_minor + 600`.

Возврат (строка 3c) делает обратное и уменьшает `spent_minor` того месяца, в котором был исходный платёж.

## D. Интеграционные события

Ядру нужно 28 событий (после решений F: минус `CollectionDeadlineReachedV1` и `TopUpOfferedV1`, плюс `TopUpSeatsReservedV1` и `SeatAssignedV1`; решения F17–F22 добавили `BundleSeatsReservedV1`, `SeatUnassignedV1` и `PlayerSelfieAcceptedV1`) от шести модулей, все версии V1. В каждом событии есть `EventId`, `OccurredAt` и `Version` агрегата; в таблицах они опущены. Notifications подписан на всё, что видит пользователь, и в колонке consumers не повторяется.

### Bookings.Contracts

| Событие | Ключевые поля | Consumers и что они делают |
| --- | --- | --- |
| `SlotHeldV1` | `BookingId`, `FieldId`, `OwnerId`, `HeldBy`, `PeriodStart`, `PeriodEnd`, `PriceMinor`, `CommissionBps`, `HoldExpiresAt`, `CollectionDeadline`, `FreeCancelUntil` | Matches: копия брони для `CreateMatch`. Payments: создаёт сбор, `target = PriceMinor` |
| `BookingExpiredV1` | `BookingId` | Matches: S8, матч `Cancelled`. Payments: закрывает сбор и payables |
| `BookingConfirmedV1` | `BookingId` | Matches: копия статуса. Access: билеты действуют |
| `BookingCollectionReopenedV1` | `BookingId` | Matches: копия статуса, вход снова открыт. Access: билеты не действуют |
| `BookingCancelledV1` | `BookingId`, `Reason` | Payments: закрывает сбор, возвращает все платежи. Matches: S8. Access: отзывает билеты |
| `BookingCompletedV1` | `BookingId`, `OwnerId` | Payments: расчёт, проводка 7. Matches: матч `Finished`, ждёт счёт |

### Matches.Contracts

| Событие | Ключевые поля | Consumers и что они делают |
| --- | --- | --- |
| `SeatReservedV1` | `SeatId`, `MatchId`, `BookingId`, `SeatNo`, `PlayerId`, `AmountMinor`, `ExpiresAt`, `ReplacesSeatId?` | Payments: создаёт payable с `id = SeatId` |
| `SeatPaidV1` | `SeatId`, `MatchId`, `BookingId`, `PlayerId` | Access: выпускает билет |
| `SeatReleasedV1` | `SeatId`, `BookingId`, `PlayerId`, `Reason` (Expired, Left, Removed, Cancelled, CoveredReleased), `Refund` | Payments: закрывает payable; при `Refund = true` возврат по ключу `seat-{SeatId}:{PaymentId}`, сумма берётся из `payable_seats` (для `SeatShare` из `payables.amount_minor`), в событии суммы нет. Access: отзывает билет |
| `SeatVacatedV1` | `SeatId`, `BookingId`, `PlayerId` | Access: отзывает билет |
| `SeatPaymentRejectedV1` | `PaymentId`, `SeatId`, `Reason` | Payments: возврат |
| `TopUpSeatsReservedV1` | `TopUpId`, `BookingId`, `CaptainId`, `Seats[]` (SeatId, AmountMinor), `ExpiresAt` | Payments: один payable `TopUp` с `id = TopUpId`, сумма = сумма по местам, и по строке `payable_seats` на каждое место |
| `BundleSeatsReservedV1` | `BundleId`, `BookingId`, `CaptainId`, `Seats[]` (SeatId, AmountMinor), `ExpiresAt` | Payments: один payable `Bundle` с `id = BundleId`, сумма = сумма по местам, и по строке `payable_seats` на каждое место. Публикуется вместо `SeatReservedV1` при `CreateMatch` с `cover_count > 0` (F17) |
| `SeatUnassignedV1` | `SeatId`, `MatchId`, `PlayerId` | Access: отзывает билет. Публикуют S11 (снятие игрока с `Covered`) и S12 |
| `SeatAssignedV1` | `SeatId`, `MatchId`, `BookingId`, `PlayerId`, `Source` (Captain, Link) | Access: выпускает билет игроку на месте, оплаченном капитаном (S9), если у игрока подходящий статус селфи (см. ниже) |
| `MatchCancelledByCaptainV1` | `MatchId`, `BookingId`, `CaptainId` | Bookings: T9 |
| `MatchResultFinalizedV1` | `MatchId`, `BookingId`, `ScoreA`, `ScoreB`, `SideA[]`, `SideB[]`, `Source` (Agreed, Timeout, Admin, NoResult), `FinalizedAt` | Players: пересчёт Elo, кроме `Source = NoResult`, и только для вошедших по QR (записи о входах по `BookingId`, см. E7) при равных составах по числу вошедших (F21). Teams: опционально |

### Payments.Contracts

| Событие | Ключевые поля | Consumers и что они делают |
| --- | --- | --- |
| `PaymentCapturedV1` | `PaymentId`, `PayableId`, `BookingId`, `SeatId?`, `SeatIds[]?` (для TopUp и Bundle), `PayerId`, `Purpose` (SeatShare, TopUp, Bundle), `AmountMinor`, `Method`, `CapturedAt` | Matches: S2 или S6 (для `Bundle` обе половины в одной транзакции). Bookings: T2 |
| `PaymentRejectedV1` | `PaymentId`, `PayableId`, `PayerId`, `Reason` (Late, CollectionClosed, Duplicate) | только Notifications |
| `PaymentRefundedV1` | `RefundId`, `PaymentId`, `BookingId`, `SeatId?`, `AmountMinor`, `Reason` | Matches: S7 при `Reason = Resold` |
| `CollectionCompletedV1` | `BookingId`, `CollectedMinor` | Bookings: T4 |
| `CollectionReopenedV1` | `BookingId`, `CollectedMinor` | Bookings: T7 |
| `BookingSettledV1` (опционально) | `BookingId`, `OwnerId`, `OwnerAmountMinor`, `CommissionMinor` | кабинет владельца |

### Access, Players, Companies

| Событие | Producer | Ключевые поля | Consumers и что они делают |
| --- | --- | --- | --- |
| `CheckInConfirmedV1` | Access | `CheckInId`, `BookingId`, `PlayerId`, `Method` (Qr, Manual), `ConfirmedAt` | Matches: отметка явки. Players: запись о входе по QR для рейтинга (F21), репутация (опционально) |
| `PlayerRatingChangedV1` | Players | `PlayerId`, `Rating`, `Version` | Matches: копия рейтинга для фильтра открытых матчей |
| `PlayerSelfieAcceptedV1` | Players | `PlayerId`, `Status` (AutoChecked, ManualReview), `Version` | Access: выпускает отложенный билет |
| `EmployeeLimitSetV1` | Companies | `CompanyId`, `TeamId`, `PlayerId`, `MonthlyLimitMinor`, `Version` | Payments: строка в `employee_limit_rules` |
| `EmployeeRemovedFromTeamV1` | Companies | `CompanyId`, `TeamId`, `PlayerId` | Payments: правило неактивно |

**Билет и селфи (F20).** Access выпускает билет по `SeatPaidV1` и `SeatAssignedV1`, только если у игрока статус селфи `AutoChecked` или `ManualReview`. Иначе билет создаётся со статусом `Pending` и становится `Issued` по `PlayerSelfieAcceptedV1` (E6). Статус `Rejected` и блокировка «Это не он» (S-02b) билет не выпускают.

### Идемпотентность consumers

Inbox Wolverine ловит повтор одного сообщения в коротком окне. От повтора бизнес-факта защищают ключи в базе:

| Consumer | Чем защищён |
| --- | --- |
| Payments, создание payable | `payables.id = SeatId`, `TopUpId` или `BundleId` (primary key) |
| Payments, места payable | `payable_seats` PRIMARY KEY `(payable_id, seat_id)` и `UNIQUE (seat_id)` |
| Payments, возврат | `refunds.refund_key` UNIQUE и `CHECK (refunded_minor <= amount_minor)` |
| Payments, любая проводка | `ledger_transactions.idempotency_key` UNIQUE |
| Bookings и Matches, переходы | условный `UPDATE ... WHERE status = <ожидаемый>`; 0 строк — переход уже сделан |
| Access, выпуск билета | `tickets.seat_id` UNIQUE |
| Players, Elo | `rating_changes (player_id, match_id)` UNIQUE |

## E. Таблицы и ограничения

Добавленное 16 ноября (F17–F22: `matches.invites`, `Bundle` в `payments.payables`, `ux_payables_one_bundle`, `payments.payable_seats`, статус `Pending` в `access.tickets`) проверено отдельным прогоном на PostgreSQL 17, раздел Players описан списком полей без DDL. DDL остальных таблиц применён к PostgreSQL (встроенный PGlite, движок 18): схема создаётся, а 17 запрещённых операций (пересечение слотов, перебор сбора, несбалансированная проводка, второй вход и другие) отклоняются нужным ограничением. Нужен PostgreSQL 15+ из-за `UNIQUE NULLS NOT DISTINCT`.

Для EF Core: статусы хранятся строкой (`HasConversion<string>()`), частичные индексы задаются через `HasFilter`, а `EXCLUDE`, триггер и расширение добавляются в миграцию через `migrationBuilder.Sql`. На строках со статусом стоит включить `xmin` как concurrency token.

### E1. Bookings

```sql
CREATE EXTENSION IF NOT EXISTS btree_gist;  -- bootstrap-миграция Api, один раз

CREATE TABLE bookings.bookings (
    id                  uuid        PRIMARY KEY,
    field_id            uuid        NOT NULL,
    owner_id            uuid        NOT NULL,
    kind                text        NOT NULL CHECK (kind IN ('Match', 'OwnerBlock')),
    held_by             uuid,
    period              tstzrange   NOT NULL,
    status              text        NOT NULL CHECK (status IN
                        ('Held', 'Collecting', 'Confirmed', 'Completed', 'Expired', 'Cancelled')),
    cancel_reason       text        CHECK (cancel_reason IN ('CollectionFailed', 'ByCaptain', 'ByOwner', 'ByAdmin')),
    price_minor         bigint      NOT NULL CHECK (price_minor >= 0),
    commission_bps      int         NOT NULL CHECK (commission_bps BETWEEN 0 AND 10000),
    hold_expires_at     timestamptz,
    collection_deadline timestamptz,
    free_cancel_until   timestamptz,
    version             bigint      NOT NULL DEFAULT 1 CHECK (version >= 1),   -- растёт на каждом переходе; это Version в событиях
    created_at          timestamptz NOT NULL,
    updated_at          timestamptz NOT NULL,
    CONSTRAINT ck_period_shape CHECK (NOT isempty(period) AND lower_inc(period) AND NOT upper_inc(period)),
    CONSTRAINT ck_cancel_reason CHECK ((status = 'Cancelled') = (cancel_reason IS NOT NULL)),
    CONSTRAINT ck_match_fields CHECK (kind <> 'Match' OR
        num_nonnulls(held_by, hold_expires_at, collection_deadline, free_cancel_until) = 4),
    CONSTRAINT ck_deadline_before_start CHECK (collection_deadline < lower(period)),
    CONSTRAINT ex_bookings_no_overlap EXCLUDE USING gist (field_id WITH =, period WITH &&)
        WHERE (status IN ('Held', 'Collecting', 'Confirmed', 'Completed'))
);

-- не больше одного неоплаченного hold на игрока
CREATE UNIQUE INDEX ux_bookings_one_hold_per_player ON bookings.bookings (held_by) WHERE status = 'Held';

-- подсчёт лимита max_collecting_per_captain под advisory lock
CREATE INDEX ix_bookings_held_by_active ON bookings.bookings (held_by) WHERE status IN ('Held', 'Collecting');

-- таймер HoldExpired, гашение просроченных в HoldSlot, метрика «зависшие брони»
CREATE INDEX ix_bookings_hold_expiry ON bookings.bookings (hold_expires_at) WHERE status = 'Held';

-- идемпотентность команд; такая же таблица в Matches, Payments, Access
CREATE TABLE bookings.requests (
    user_id      uuid        NOT NULL,
    request_id   uuid        NOT NULL,
    payload_hash bytea       NOT NULL,
    status_code  int         NOT NULL,
    response     jsonb,
    created_at   timestamptz NOT NULL,
    PRIMARY KEY (user_id, request_id)
);
```

Лимит `max_collecting_per_captain` не выражается индексом (нужно «не больше двух»), поэтому `HoldSlot` берёт `pg_advisory_xact_lock(hashtext(held_by::text))` и считает строки игрока в `Held` и `Collecting` в той же транзакции. Лимит считается по создателю брони (`held_by`); после передачи капитанства бронь остаётся в лимите создателя — для диплома допустимо.

Истёкший hold не блокирует слот навсегда. `HoldSlot` в своей транзакции сначала переводит в `Expired` все просроченные `Held` (`hold_expires_at <= now`) **этого поля и этого игрока** (условный `UPDATE ... WHERE status = 'Held' AND hold_expires_at <= @now`, `version + 1`), затем вставляет свою строку. Просроченные по полю освобождают слот (иначе `ex_bookings_no_overlap`), просроченные по игроку — `ux_bookings_one_hold_per_player`: таймер `HoldExpired` срабатывает на 60 с позже, и без этого игрок получил бы ложный `Bookings.HoldAlreadyActive` на чужом поле. Каждая погашенная бронь публикует `BookingExpiredV1` через outbox в той же транзакции. Если вставка затем падает (`SlotTaken`), откатывается и гашение: бронь погасит таймер.

Таймер `HoldExpired` меняет бронь только при `status = 'Held' AND hold_expires_at <= now`; при 0 строк он ничего не делает (бронь уже оплачена, погашена лениво или отменена). Событие `SlotHeldV1` и планирование `HoldExpired` идут через outbox Wolverine в той же транзакции, что и вставка брони.

**Блокировки `HoldSlot`.** Транзакция берёт две блокировки по порядку: `pg_advisory_xact_lock(hashtext(<user_id>))`, затем (после повторной проверки `requests`) `pg_advisory_xact_lock(hashtext('field:' || <field_id>))`. Первая упорядочивает действия игрока и подсчёт лимита. Вторая нужна не для корректности (её гарантирует `ex_bookings_no_overlap`), а чтобы вставки на одно поле шли по очереди: две одновременные вставки пересекающихся броней видят незакоммиченные строки друг друга внутри проверки исключающего ограничения и ждут друг друга, PostgreSQL разрывает такой цикл как `40P01 deadlock detected`, по одной жертве в секунду, и клиент получил бы 500 вместо `Bookings.SlotTaken`. Порядок «игрок, потом поле» одинаков у всех транзакций, поэтому цикла между двумя блокировками нет. Повтор транзакции по `40P01` не подходит: жертва возвращается и снова входит в цикл ожидания. Команда владельца «блокировка времени» (T10) вставляет строку `OwnerBlock` в ту же таблицу и обязана брать ту же блокировку поля.

**Порядок guard'ов в `HoldSlot`.** Проверка `min_lead_minutes` (`startsAt >= now + min_lead_minutes`) выполняется до блокировок и вставки, но после лёгкого чтения `bookings.requests` по ключу `(user_id, request_id)`: повтор старого успешного запроса возвращает сохранённый ответ, даже если до слота уже меньше `min_lead_minutes` (правило 6), а новый запрос с теми же условиями получает `Bookings.TooCloseToStart`. Ограничение `ck_deadline_before_start` — страховка, а не источник ошибок для пользователя, а его срабатывание (`23514`) считается дефектом (`Failure`, 500). Чтобы страховка не срабатывала из-за настроек, при старте проверяется `min_lead_minutes > late_collection_minutes`.

**Цена и правила поля.** Цена, владелец, часы работы и сетка периодов принадлежат Fields. `HoldSlot` читает их через read-only фасад `IFieldsQueries` (в `Fields.Contracts`) и копирует цену и `owner_id` в бронь: решение о деньгах не читает копию (правило 3 в `CLAUDE.md`). `commission_bps` — платформенная настройка, не данные Fields: она копируется в бронь из секции `Bookings` конфигурации. До появления модуля Fields в срезе Bookings существует только контракт `IFieldsQueries`, в тестах его заменяет fake. Настройки платформы из таблицы выше до появления админского хранилища берутся из секции `Bookings` конфигурации и копируются в бронь при создании.

**Идемпотентность `HoldSlot`.** Два одновременных запроса с одним `(user_id, request_id)`: второй упирается в первичный ключ `bookings.requests`, откатывает свою транзакцию и возвращает сохранённый ответ первого (200); при другом хеше запроса — 409. В `requests` сохраняются только успешные ответы: бизнес-отказы (`SlotTaken` и др.) со временем меняются, повтор должен получить свежий результат.

### E2. Matches: матч и места

```sql
CREATE TABLE matches.matches (
    id                  uuid        PRIMARY KEY,
    booking_id          uuid        NOT NULL UNIQUE,
    captain_id          uuid        NOT NULL,
    capacity            int         NOT NULL CHECK (capacity BETWEEN 2 AND 30),
    access              text        NOT NULL CHECK (access IN ('Closed', 'Open', 'OpenByRequest')),
    rating_min          int,
    rating_max          int,
    status              text        NOT NULL CHECK (status IN ('Draft', 'Active', 'Finished', 'Cancelled')),
    -- копия фактов брони из событий Bookings: для поиска и показа; денежные guard'ы читают IBookingsQueries
    booking_status      text        NOT NULL,
    starts_at           timestamptz NOT NULL,
    price_minor         bigint      NOT NULL,
    collection_deadline timestamptz NOT NULL,
    free_cancel_until   timestamptz NOT NULL,
    CONSTRAINT ck_rating_range CHECK (rating_min <= rating_max),
    UNIQUE (id, capacity)
);

CREATE TABLE matches.seats (
    id               uuid        PRIMARY KEY,
    match_id         uuid        NOT NULL,
    match_capacity   int         NOT NULL,
    seat_no          int         NOT NULL,
    amount_minor     bigint      NOT NULL CHECK (amount_minor > 0),
    purpose          text        NOT NULL DEFAULT 'SeatShare' CHECK (purpose IN ('SeatShare', 'TopUp')),
    player_id        uuid,       -- NULL у места доплаты капитана, пока он никого не вписал (S9)
    payer_id         uuid        NOT NULL,
    status           text        NOT NULL CHECK (status IN
                     ('Reserved', 'Paid', 'Vacated', 'Covered', 'Resold', 'Released', 'Expired')),
    expires_at       timestamptz,
    replaces_seat_id uuid        REFERENCES matches.seats (id),
    payment_id       uuid,
    created_at       timestamptz NOT NULL,
    FOREIGN KEY (match_id, match_capacity) REFERENCES matches.matches (id, capacity),
    CONSTRAINT ck_seat_no CHECK (seat_no BETWEEN 1 AND match_capacity),
    CONSTRAINT ck_reserved_has_expiry CHECK (status <> 'Reserved' OR expires_at IS NOT NULL),
    CONSTRAINT ck_occupant CHECK (player_id IS NOT NULL OR purpose = 'TopUp')
);

-- один занявший на номер места
CREATE UNIQUE INDEX ux_seats_taken  ON matches.seats (match_id, seat_no)   WHERE status IN ('Reserved', 'Paid');
-- одни деньги на номер места
CREATE UNIQUE INDEX ux_seats_funded ON matches.seats (match_id, seat_no)   WHERE status IN ('Paid', 'Vacated', 'Covered');
-- одно активное место на игрока в матче (включая вписанного на место доплаты)
CREATE UNIQUE INDEX ux_seats_player ON matches.seats (match_id, player_id) WHERE status IN ('Reserved', 'Paid', 'Covered');
```

Вместимость гарантирует пара `ck_seat_no` + `ux_seats_taken`: номеров ровно `capacity`, на каждом не больше одного занявшего. Свободный номер выбирается под `SELECT ... FOR UPDATE` строки матча, поэтому входы в один матч идут по очереди и повторы не нужны. При замене сначала прежнее место переводится в `Resold`, потом новое в `Paid`: обратный порядок нарушает `ux_seats_funded`.

**Приглашения по ссылке (F18).**

```sql
CREATE TABLE matches.invites (
    id                 uuid        PRIMARY KEY,
    match_id           uuid        NOT NULL REFERENCES matches.matches (id),
    created_by         uuid        NOT NULL,
    token_hash         bytea       NOT NULL UNIQUE,
    short_code         text        NOT NULL UNIQUE,   -- 6–8 символов, для ввода после установки
    requires_approval  boolean     NOT NULL DEFAULT false,
    expires_at         timestamptz NOT NULL,          -- не позже начала матча
    revoked_at         timestamptz,
    created_at         timestamptz NOT NULL
);
```

Ссылка показывает только страницу матча (поле, время, «место оплачено»); токен хранится хешем.

### E3. Payments: сбор, payables, платежи, возвраты

```sql
CREATE TABLE payments.collections (
    booking_id      uuid   PRIMARY KEY,
    target_minor    bigint NOT NULL CHECK (target_minor > 0),
    collected_minor bigint NOT NULL DEFAULT 0,
    status          text   NOT NULL CHECK (status IN ('Open', 'Closed', 'Settled')),
    CONSTRAINT ck_collected CHECK (collected_minor BETWEEN 0 AND target_minor)
);

CREATE TABLE payments.payables (
    id                  uuid        PRIMARY KEY,   -- = seat_id для доли места, TopUpId для TopUp, BundleId для Bundle
    booking_id          uuid        NOT NULL REFERENCES payments.collections (booking_id),
    purpose             text        NOT NULL CHECK (purpose IN ('SeatShare', 'TopUp', 'Bundle')),
    payer_id            uuid        NOT NULL,
    amount_minor        bigint      NOT NULL CHECK (amount_minor > 0),
    expires_at          timestamptz NOT NULL,
    status              text        NOT NULL CHECK (status IN ('Open', 'Paid', 'Closed')),
    replaces_payable_id uuid        REFERENCES payments.payables (id)
);
CREATE UNIQUE INDEX ux_payables_one_topup ON payments.payables (booking_id)
    WHERE purpose = 'TopUp' AND status = 'Open';
-- одна оплата при создании матча на бронь (F17)
CREATE UNIQUE INDEX ux_payables_one_bundle ON payments.payables (booking_id)
    WHERE purpose = 'Bundle';

-- места, которые оплачивает payable TopUp или Bundle, и сумма каждого места;
-- заполняется из TopUpSeatsReservedV1 и BundleSeatsReservedV1 (Seats[] с AmountMinor)
CREATE TABLE payments.payable_seats (
    payable_id   uuid   NOT NULL REFERENCES payments.payables (id),
    seat_id      uuid   NOT NULL UNIQUE,   -- место принадлежит ровно одному payable
    amount_minor bigint NOT NULL CHECK (amount_minor > 0),
    PRIMARY KEY (payable_id, seat_id)
);

CREATE TABLE payments.payments (
    id             uuid        PRIMARY KEY,
    payable_id     uuid        NOT NULL REFERENCES payments.payables (id),
    booking_id     uuid        NOT NULL,
    payer_id       uuid        NOT NULL,
    request_id     uuid        NOT NULL,
    method         text        NOT NULL CHECK (method IN ('Card', 'Corporate')),
    amount_minor   bigint      NOT NULL CHECK (amount_minor > 0),
    refunded_minor bigint      NOT NULL DEFAULT 0,
    status         text        NOT NULL CHECK (status IN ('Pending', 'Captured', 'CapturedLate', 'Failed', 'Unknown')),
    provider_ref   text,
    company_id     uuid,
    team_id        uuid,
    limit_period   date,
    created_at     timestamptz NOT NULL,
    captured_at    timestamptz,
    UNIQUE (payer_id, request_id),
    CONSTRAINT ck_refunded CHECK (refunded_minor BETWEEN 0 AND amount_minor),
    CONSTRAINT ck_corporate CHECK (num_nonnulls(company_id, team_id, limit_period)
                                   = CASE method WHEN 'Corporate' THEN 3 ELSE 0 END)
);
CREATE UNIQUE INDEX ux_payments_provider_ref ON payments.payments (provider_ref) WHERE provider_ref IS NOT NULL;
-- второй принятый платёж по тому же payable невозможен: он становится CapturedLate и возвращается
CREATE UNIQUE INDEX ux_payments_one_capture  ON payments.payments (payable_id)   WHERE status = 'Captured';

CREATE TABLE payments.refunds (
    id           uuid        PRIMARY KEY,
    payment_id   uuid        NOT NULL REFERENCES payments.payments (id),
    amount_minor bigint      NOT NULL CHECK (amount_minor > 0),
    reason       text        NOT NULL CHECK (reason IN
                 ('Left', 'Removed', 'Resold', 'CollectionFailed', 'CancelledByCaptain', 'CancelledByOwner', 'Late', 'Rejected', 'Dispute')),
    refund_key   text        NOT NULL UNIQUE,   -- seat-{seatId}:{paymentId}, cancel-{paymentId}, late-{paymentId}
    status       text        NOT NULL CHECK (status IN ('Pending', 'Done', 'Failed')),
    provider_ref text,
    created_at   timestamptz NOT NULL
);

-- входящие webhooks провайдера: повтор с тем же id игнорируется
CREATE TABLE payments.provider_events (
    provider_event_id text        PRIMARY KEY,
    received_at       timestamptz NOT NULL,
    payload           jsonb       NOT NULL,
    processed_at      timestamptz
);
```

**`Bundle` (F17).** При `CreateMatch` с `cover_count > 0` Matches публикует `BundleSeatsReservedV1` вместо `SeatReservedV1`, а Payments создаёт один payable `Bundle` с `id = BundleId` на сумму доли капитана и всех выбранных мест. Собственного payable доли у места капитана в этом случае нет. Срок оплаты — `hold_expires_at`: не оплатил — hold истекает (T3), места `Released` (S8). Источник `Corporate` разрешён, только если вся сумма `Bundle` помещается в остаток месячного лимита пары (команда, сотрудник), иначе платить можно только картой (F19); разделённой оплаты нет. Платёж один, а возвраты идут по местам частичными возвратами этого платежа с ключом `seat-{seatId}:{paymentId}`; при отмене (T9, T10) сумма возвратов по всем местам равна сумме платежа. Сумму возврата за место Payments берёт из `payable_seats` (для `SeatShare`, где `payables.id = seat_id`, из `payables.amount_minor`), а не из события: `SeatReleasedV1` суммы не несёт. Сумма строк `payable_seats` равна `payables.amount_minor`; это проверяет consumer в той же транзакции, которая создаёт payable. При `cover_count = 0` остаётся прежний поток с `SeatReservedV1`.

Принятие платежа — одна транзакция из двух условных обновлений и проводки:

```sql
UPDATE payments.payables SET status = 'Paid'
WHERE id = @payable AND status = 'Open' AND expires_at >= @now;        -- 0 строк: поздний платёж, проводка 10

UPDATE payments.collections SET collected_minor = collected_minor + @amount
WHERE booking_id = @booking AND status = 'Open'
  AND collected_minor + @amount <= target_minor                       -- 0 строк: сбор закрыт или переполнен → в той же транзакции payable → Closed,
                                                                      --   платёж CapturedLate, проводка 10
RETURNING collected_minor = target_minor AS completed;                 -- true: CollectionCompletedV1
```

### E4. Payments: ledger

```sql
CREATE TABLE payments.accounts (
    id        uuid PRIMARY KEY,
    code      text NOT NULL CHECK (code IN ('psp_clearing', 'bank', 'escrow', 'company_balance',
                   'refunds_in_transit', 'owner_payable', 'owner_frozen', 'commission_revenue')),
    owner_ref uuid,   -- бронь, компания или владелец; NULL у общих счетов
    UNIQUE NULLS NOT DISTINCT (code, owner_ref)
);

CREATE TABLE payments.ledger_transactions (
    id              uuid        PRIMARY KEY,
    kind            text        NOT NULL,
    booking_id      uuid,
    payment_id      uuid        REFERENCES payments.payments (id),
    idempotency_key text        NOT NULL UNIQUE,
    occurred_at     timestamptz NOT NULL
);

CREATE TABLE payments.ledger_entries (
    id             bigint  GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    transaction_id uuid    NOT NULL REFERENCES payments.ledger_transactions (id),
    account_id     uuid    NOT NULL REFERENCES payments.accounts (id),
    side           char(1) NOT NULL CHECK (side IN ('D', 'C')),
    amount_minor   bigint  NOT NULL CHECK (amount_minor > 0)
);
CREATE INDEX ix_ledger_entries_account ON payments.ledger_entries (account_id);

-- опционально: баланс транзакции проверяется на COMMIT
CREATE FUNCTION payments.assert_tx_balanced() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF (SELECT COALESCE(SUM(CASE side WHEN 'D' THEN amount_minor ELSE -amount_minor END), 0)
        FROM payments.ledger_entries WHERE transaction_id = NEW.transaction_id) <> 0 THEN
        RAISE EXCEPTION 'ledger transaction % is not balanced', NEW.transaction_id;
    END IF;
    RETURN NULL;
END $$;

CREATE CONSTRAINT TRIGGER trg_ledger_balanced AFTER INSERT ON payments.ledger_entries
    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION payments.assert_tx_balanced();
```

Роли приложения на эти три таблицы выдаются только `SELECT` и `INSERT`. Триггер можно заменить property-тестом, если все проводки идут через один класс `LedgerPoster`.

### E5. Payments: корпоративный баланс и лимиты сотрудников

```sql
CREATE TABLE payments.company_balances (
    company_id    uuid   PRIMARY KEY,
    balance_minor bigint NOT NULL CHECK (balance_minor >= 0)
);

-- копия правил из Companies (EmployeeLimitSetV1)
CREATE TABLE payments.employee_limit_rules (
    team_id             uuid    NOT NULL,
    player_id           uuid    NOT NULL,
    company_id          uuid    NOT NULL,
    monthly_limit_minor bigint  NOT NULL CHECK (monthly_limit_minor >= 0),
    active              boolean NOT NULL DEFAULT true,
    version             bigint  NOT NULL,
    PRIMARY KEY (team_id, player_id)
);

CREATE TABLE payments.employee_month_spend (
    team_id     uuid   NOT NULL,
    player_id   uuid   NOT NULL,
    period      date   NOT NULL CHECK (EXTRACT(DAY FROM period) = 1),   -- первый день месяца, Asia/Baku
    limit_minor bigint NOT NULL CHECK (limit_minor >= 0),
    spent_minor bigint NOT NULL DEFAULT 0,
    PRIMARY KEY (team_id, player_id, period),
    CONSTRAINT ck_spent CHECK (spent_minor BETWEEN 0 AND limit_minor)
);
```

Корпоративное списание проходит обе проверки атомарно, всегда в этом порядке:

```sql
INSERT INTO payments.employee_month_spend (team_id, player_id, period, limit_minor)
SELECT team_id, player_id, @period, monthly_limit_minor
FROM payments.employee_limit_rules
WHERE team_id = @team AND player_id = @player AND active
ON CONFLICT DO NOTHING;

UPDATE payments.employee_month_spend SET spent_minor = spent_minor + @amount
WHERE team_id = @team AND player_id = @player AND period = @period
  AND spent_minor + @amount <= limit_minor;          -- 0 строк: Payments.EmployeeLimitExceeded

UPDATE payments.company_balances SET balance_minor = balance_minor - @amount
WHERE company_id = @company AND balance_minor >= @amount;   -- 0 строк: Payments.CompanyBalanceInsufficient
```

Когда HR меняет лимит в середине месяца, текущая строка получает `limit_minor = GREATEST(@new, spent_minor)`: понижение ниже потраченного запрещает новые траты, но не ломает `ck_spent`.

### E6. Access: билеты и check-ins

```sql
CREATE TABLE access.tickets (
    id          uuid        PRIMARY KEY,
    seat_id     uuid        NOT NULL,
    booking_id  uuid        NOT NULL,
    field_id    uuid        NOT NULL,
    player_id   uuid        NOT NULL,
    status      text        NOT NULL CHECK (status IN ('Pending', 'Issued', 'Revoked')),
    valid_from  timestamptz NOT NULL,
    valid_until timestamptz NOT NULL,
    key_id      smallint,               -- каким ключом подписан QR; пуст, пока билет Pending
    CONSTRAINT ck_validity CHECK (valid_from < valid_until),
    CONSTRAINT ck_ticket_key CHECK (CASE status WHEN 'Issued' THEN key_id IS NOT NULL WHEN 'Pending' THEN key_id IS NULL ELSE true END)
);
CREATE UNIQUE INDEX ux_tickets_active ON access.tickets (booking_id, player_id) WHERE status IN ('Pending', 'Issued');
CREATE UNIQUE INDEX ux_tickets_one_per_seat ON access.tickets (seat_id) WHERE status IN ('Pending', 'Issued');   -- снятый игрок освобождает место для нового билета

CREATE TABLE access.check_ins (
    id            uuid        PRIMARY KEY,
    booking_id    uuid        NOT NULL,
    field_id      uuid        NOT NULL,
    player_id     uuid        NOT NULL,
    ticket_id     uuid        REFERENCES access.tickets (id),
    method        text        NOT NULL CHECK (method IN ('Qr', 'Manual')),
    status        text        NOT NULL CHECK (status IN ('Scanned', 'Confirmed', 'Rejected')),
    manual_reason text,
    staff_id      uuid        NOT NULL,
    request_id    uuid        NOT NULL,
    scanned_at    timestamptz NOT NULL,
    decided_at    timestamptz,
    UNIQUE (staff_id, request_id),
    CONSTRAINT ck_qr_has_ticket CHECK ((method = 'Qr') = (ticket_id IS NOT NULL)),
    CONSTRAINT ck_manual_reason CHECK (CASE method WHEN 'Manual'
        THEN COALESCE(char_length(manual_reason), 0) >= 5 ELSE manual_reason IS NULL END),
    CONSTRAINT ck_decided CHECK ((status = 'Scanned') = (decided_at IS NULL))
);

-- к каким комплексам допущен сотрудник; S-00 выбирает один из них на смену
-- заполняет Access по событиям Fields (StaffAssignedV1 / StaffUnassignedV1); связь поле → комплекс — копия из FieldCreatedV1
CREATE TABLE access.staff_assignments (
    staff_id   uuid NOT NULL,
    complex_id uuid NOT NULL,
    PRIMARY KEY (staff_id, complex_id)
);

-- вход засчитывается один раз и только после подтверждения сотрудником
CREATE UNIQUE INDEX ux_check_ins_one_entry ON access.check_ins (booking_id, player_id) WHERE status = 'Confirmed';
```

Сканирование создаёт строку `Scanned`, и входом она не считается. Сотрудник сверяет человека и переводит её в `Confirmed` или `Rejected`. Ручной впуск — строка сразу `Confirmed` с `method = 'Manual'` и причиной не короче 5 символов.

**Билет и селфи (F20).** Билет создаётся по `SeatPaidV1` и `SeatAssignedV1`. Если у игрока статус селфи `AutoChecked` или `ManualReview`, билет сразу `Issued` и подписан (`key_id`). Иначе строка создаётся со статусом `Pending`: `key_id` пуст, QR игроку не выдаётся, вход невозможен ни по QR, ни вручную (F10). По `PlayerSelfieAcceptedV1` Access переводит `Pending` игрока в `Issued` и подписывает: `UPDATE ... SET status = 'Issued', key_id = @key WHERE player_id = @player AND status = 'Pending' AND valid_until > @now`, 0 строк — переход уже сделан. Если место освободилось раньше селфи, `Pending` отзывается так же, как `Issued` (`Revoked`). Статус селфи `Rejected` оставляет билет `Pending`.

### E7. Players: поля, нужные правилам F20–F22

DDL профиля игрока пока не написан (модуль Players тонкий). Правила требуют таких полей:

- `experience` (`Rare`, `Regular`, `Club`), `rating` int, `rated_matches` int (счётчик рейтинговых матчей; от `rating_new_matches` и больше K = `rating_k_regular`, дальше счётчик по смыслу не растёт);
- `selfie_status` (`None`, `AutoChecked`, `ManualReview`, `Rejected`), `selfie_updated_at`, `selfie_entry_confirmations` int (сбрасывается новым фото);
- `phone_changed_at` и история номеров `players.phone_history (player_id, phone, valid_from, valid_to, reason)`;
- `rating_changes.k_factor smallint` рядом с уникальным ключом `(player_id, match_id)`: коэффициент записывается, чтобы пересчёт был воспроизводим;
- `players.qr_entries (booking_id, player_id)`: локальная запись о входах по QR из `CheckInConfirmedV1` (`Method = Qr`). Она нужна рейтингу (F21): `MatchResultFinalizedV1` несёт `BookingId`, по нему Players находит вошедших.

## F. Решения по открытым вопросам (14–16 ноября)

Все 22 пункта закрыты (F15 и F16 добавлены 15 ноября по проверке экранов, F15 упрощён после второй проверки Fable; F17–F22 добавлены 16 ноября по ответам Fable и решениям Омара). Решения уже внесены в разделы выше.

| № | Вопрос | Решение |
| --- | --- | --- |
| F1 | Разрывная формула дедлайна | `collection_deadline = max(start − 3 ч, created + 30 мин)` |
| F2 | Сколько времени на доплату капитана | Окна после дедлайна нет. Капитан доплачивает свободные места в любой момент сбора (`CoverFreeSeats`), на дедлайне несобранная бронь отменяется (T5). За 30 мин до дедлайна push капитану о недоборе. Состояние `TopUpWindow` и таймер `TopUpExpired` убраны |
| F3 | Матч близко к началу | Создавать не ближе 60 мин до начала, `ck_deadline_before_start` |
| F4 | Отмена подтверждённого матча капитаном | До `free_cancel_until` — с полным возвратом. Позже отменить нельзя, только передать капитанство. В `Collecting` — всегда с возвратом |
| F5 | Бесплатное удержание слота | Не больше 2 броней в `Held` или `Collecting` на игрока. В календаре владельца такие брони видны как «идёт сбор» |
| F6 | Второй капитан | Сторона A — капитан матча, капитана стороны B назначает капитан матча при делении (по умолчанию первый в списке стороны B) |
| F7 | Счёт не ввёл никто | `NoResult` через 72 ч, рейтинг не меняется. Счёт принимается только от капитана с подтверждённым входом |
| F8 | Сотрудник в двух командах | Лимит на пару (команда, сотрудник); команду выбирают при оплате; матчи любые; доплата капитана с корпоративного баланса по тем же правилам |
| F9 | 10 минут после одобрения, игрок не в сети | Как в B2, плюс push и SMS в момент одобрения |
| F10 | Кого впускать вручную | Только игрока с местом `Paid` или вписанного на место `Covered` (S9: капитаном через `AssignCoveredSeat` или по ссылке через `ClaimCoveredSeat`) |
| F11 | Клиент обгоняет событие | Read-only фасады в `*.Contracts` для запросов; команды между модулями по-прежнему только событиями. Ответ 409 `NotReady` с повтором остаётся страховкой |
| F12 | `held_by` устаревает | Bookings не использует `held_by` для прав после создания; отмена капитаном — через Matches (T9) |
| F13 | Спор после выплаты | Выплата владельцу не раньше конца матча + 48 ч; `owner_payable` может уйти в минус и зачитывается в следующих выплатах |
| F15 | Принятый игрок не оплатил, а капитан готов доплатить | Перехвата чужого места нет. У принятого игрока 10 минут на оплату; не оплатил — место освобождается (S3), капитан доплачивает его (S6) и может вписать туда этого же игрока (S9), тот играет за счёт капитана. Экран M-18b |
| F16 | Капитан удаляет игрока с оплаченным местом | `RemovePlayer` с теми же правилами денег, что выход (S4/S5): во время сбора возврат сразу, после — по правилу 24 ч. Экран M-18c |
| F14 | Кто владеет процессом | Процессом и временем владеет Bookings, Payments — сбором и ledger, блокировка времени — строка `OwnerBlock` в Bookings |
| F17 | Капитан платит за места при создании матча | В `CreateMatch` капитан выбирает `cover_count` (0–capacity−1): сколько мест, кроме своего, он оплачивает сразу. Один платёж, один payable `Bundle` на сумму своей доли и всех выбранных мест. Это тот же механизм, что S6, но в момент создания, поэтому второго списания нет. Если `1 + cover_count = capacity`, после оплаты бронь сразу `Confirmed` |
| F18 | Занять оплаченное место по ссылке | Капитан создаёт ссылку-приглашение на оплаченные места. Приглашённый регистрируется (телефон, имя) и занимает свободное место `Covered` командой `ClaimCoveredSeat`. Если капитан включил «после моего подтверждения», вместо этого создаётся заявка, и капитан одобряет её через S9. Рейтинговый фильтр открытого матча на такие места не действует |
| F19 | Корпоративный баланс и `Bundle` | Источник `Corporate` разрешён, только если вся сумма `Bundle` помещается в остаток месячного лимита пары (команда, сотрудник) по F8. Иначе платить можно только картой. Разделённой оплаты (часть с баланса, часть картой) нет |
| F20 | Селфи | Селфи снимается только в приложении и проходит автопроверки на телефоне. Его можно отложить («Sonra»), но билет выдаётся только при статусе селфи `AutoChecked` или `ManualReview`. Пересъёмка закрыта за 2 часа до начала любого матча, где у игрока есть место. Новое фото сбрасывает счётчик «подтверждено на входе». «Это не он» (S-02b) блокирует билет до решения модератора |
| F21 | Стартовый рейтинг | Вместо «уровня игры» вопрос об опыте: 1100 (редко, для удовольствия), 1200 (регулярно, раз в неделю и чаще), 1300 (секция или лига). До ответа 1200. Первые 10 рейтинговых матчей K = 48, затем 24. Рейтинг меняется только у вошедших по QR и только если составы равны по числу вошедших. Матч `NoResult` не идёт в счёт десяти. В открытом матче не больше двух игроков с меткой «Yeni», допуск новичка по рейтингу 100 очков, оценки игроков (M-27) в рейтинг не входят |
| F22 | Номер телефона и вход | Номер — способ входа, личность — аккаунт и SİMA. Смена номера в профиле: код на новый номер, SMS на старый «если это не вы — отмените» (24 часа), не чаще раза в 30 дней, остальные сессии закрываются. Восстановление без номера через SİMA, иначе модератор. Вход с нового устройства в аккаунт, не использованный 90 дней, требует проверки «это вы?». Лимиты SMS и блокировок — настройки платформы (см. выше). Где живёт код входа (модуль Identity или расширение Keycloak) решается отдельным срезом |

### Что можно не делать в первой версии

- Счета `psp_fees` и `owner_frozen` вместе со спорами о деньгах (проводки 9, 9a, 9b).
- Триггер баланса ledger, если есть property-тест.
- События `BookingSettledV1` и `CheckInConfirmedV1` для Players, подписка Teams на результат.
- Перевод денег провайдера на счёт отдельной проводкой: с fake-провайдером достаточно одного счёта активов.

### Добавлено после второй проверки (15 ноября)

- **Платёж у провайдера.** `Pending` → `Captured` или `Failed` по webhook. Нет ответа 30 с → `Unknown`. Таймер `PaymentReconcile` (каждые 5 мин) спрашивает провайдера по `provider_ref` и переводит `Unknown` в `Captured` или `Failed`; дальше обычная ветка с условными `UPDATE` выше. Поздний `Captured` — `CapturedLate` и возврат.
- **Выплаты владельцу.** Таблица `payments.payouts (id, owner_id, period_from, period_to, amount_minor, iban_masked, status IN ('Planned','Sent','Failed','Paid'), retry_of uuid NULL)`. Каждый понедельник в выплату входит `owner_payable` по матчам, закончившимся раньше чем 48 ч назад. `Failed` переносится в следующую выплату (`retry_of`).
- **Уведомления.** `notifications.deliveries` с уникальным ключом `(event_id, channel, recipient_id)` — повтор события не шлёт второе SMS. Клиент после reconnect SignalR перечитывает состояние по API, push — только сигнал.
- **Пока без DDL** (не мешает ядру, добавить до API этих экранов): стороны и счёт матча (`match_sides`, `score_reports`), заявки на вход в матч (включая `CoveredSeatClaim`, F18), выплаты (выше).
- **Известное ограничение.** Если в подтверждённом матче после дедлайна откатился платёж замены (`SeatPaymentRejectedV1`), `collected` падает ниже цены и T7 отменяет матч, возможно незадолго до начала. Гонка редкая; для диплома принято как есть.
