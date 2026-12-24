# Oyna: ядро бронирования — состояния, события, таблицы

24 дек. 2026 · переписан после смены решений: онлайн-оплаты нет, бронь подтверждается созданием матча, вход — свой модуль Identity.

> Источник истины для Bookings, Matches и Access. Правила кода и границ модулей — в `CLAUDE.md`. Контракт входа — `docs/api/auth.yaml`.

## Основа

**Онлайн-оплаты нет.** Цена — только информация: копируется в бронь при hold, показывается игрокам, оплачивается на поле. Модуля Payments, ledger, возвратов и группового сбора нет.

| Модуль | Владеет | Решает |
| --- | --- | --- |
| Bookings | слот, статус брони, hold, конец периода | истёк ли hold, подтверждена ли бронь, отмена |
| Matches | матч, места, капитан, заявки, приглашения, счёт | кому выдать место, когда счёт финален |
| Access | билеты, входы | впустить ли игрока |

Два правила:

1. **Таймер — подсказка, состояние — истина.** Каждый таймер — durable scheduled message Wolverine. Обработчик делает условный `UPDATE ... WHERE status = ...` и ничего не делает, если строк 0.
2. **Бронь подтверждается созданием матча.** Hold (10 мин) живёт, только пока капитан заполняет форму матча. Матч создан → бронь `Confirmed`. Не успел → `Expired`, слот свободен.

### Настройки платформы

Первые восемь строк задаёт админ на A-16 (модуль Settings, `docs/api/settings.yaml`), остальные — секции конфигурации модулей. Новое значение действует только на новые брони и матчи: созданные хранят свои.

| Настройка | Значение | Где используется |
| --- | --- | --- |
| `hold_minutes` | 10 | `bookings.hold_expires_at` |
| `min_lead_minutes` | 60 | guard `HoldSlot` |
| `active_match_limit` | 2 | guard `HoldSlot`: `Held` и ещё не закончившиеся `Confirmed` игрока; в Matches — при входе в матч |
| `free_cancellation_hours` | 24 | `bookings.free_cancel_until`; отмена и выход без штрафа |
| `entry_opens_minutes` | 30 | начало срока билета в Access |
| `score_timeout_hours` (`secondCaptainHours`) | 24 | таймер ответа второго капитана в Matches |
| `no_result_hours` | 72 | таймер матча без счёта в Matches |
| `auto_block_no_shows` | 3 | неявок за 30 дней до автоматической блокировки |
| `timer_grace_seconds` | 60 | сдвиг таймера hold |
| `otp_ttl_minutes`, `otp_max_attempts` | 5, 5 | время жизни и попытки одного SMS-кода |
| `otp_resend_seconds` | 60 | пауза между кодами на номер |
| `otp_per_phone_hour` | 5 | кодов на номер в час |
| `otp_failed_per_phone_hour` | 10 | неверных вводов на номер в час |
| `otp_per_ip_minute` | задаёт конфиг | лимит запросов кода и проверки с одного IP |
| `selfie_retake_lock_hours` | 2 | запрет пересъёмки перед матчем (F20) |
| `rating_start_rare`, `_regular`, `_club` | 1100, 1200, 1300 | стартовый рейтинг (F21) |
| `rating_k_new`, `rating_k_regular`, `rating_new_matches` | 48, 24, 10 | скорость изменения (F21) |
| `rating_newbie_tolerance`, `max_newbies_per_open_match` | 100, 2 | допуск новичка в открытых матчах (F21) |

### Таймеры

| Таймер | Модуль | Срабатывает | Переход |
| --- | --- | --- | --- |
| `HoldExpired` | Bookings | `hold_expires_at + 60 с` | T3 |
| `BookingEnded` | Bookings | конец периода | T8 |
| `ScoreTimeout` | Matches | первый счёт + 24 ч | счёт финален |
| `NoResult` | Matches | конец матча + 72 ч | результата нет, рейтинг не меняется |

## A. Машина состояний

### A1. Бронь (Bookings)

```mermaid
stateDiagram-v2
    [*] --> Held: T1 HoldSlot
    Held --> Confirmed: T2 капитан создал матч
    Held --> Expired: T3 hold истёк
    Confirmed --> Completed: T8 конец периода
    Confirmed --> Cancelled: T9 капитан / T10 владелец, админ
    Held --> Cancelled: T10 владелец, админ
    Expired --> [*]
    Cancelled --> [*]
    Completed --> [*]
```

| № | Переход | Модуль и триггер | Guard |
| --- | --- | --- | --- |
| T1 | — → `Held` | Bookings, команда `HoldSlot` | exclusion constraint по слоту; у игрока нет другой брони в `Held`; активных броней меньше `active_match_limit`; до начала не меньше `min_lead_minutes` |
| T2 | `Held` → `Confirmed` | Bookings, событие `MatchCreatedV1` | `status = Held`. Срок hold не проверяется: таймер срабатывает на 60 с позже, этот запас закрывает гонку «создал на последней секунде». Если бронь уже `Expired`, событие игнорируется, а Matches отменяет матч по `BookingExpiredV1` (S4) |
| T3 | `Held` → `Expired` | Bookings, таймер `HoldExpired` или ленивое гашение в `HoldSlot` | `status = Held AND hold_expires_at <= now` |
| T8 | `Confirmed` → `Completed` | Bookings, таймер `BookingEnded` | `status = Confirmed` |
| T9 | `Confirmed` → `Cancelled (ByCaptain)` | Matches проверяет капитана и публикует `MatchCancelledByCaptainV1`; Bookings меняет статус | до начала матча |
| T10 | `Held`, `Confirmed` → `Cancelled (ByOwner` или `ByAdmin)` | Bookings, команда владельца (отмена или блокировка времени) или админа | поле принадлежит владельцу |

Номера T4–T7 убраны вместе со сбором денег; остальные сохранены, чтобы ссылки не съехали.

- **Отмена побеждает.** `MatchCreatedV1` к отменённой или истёкшей брони игнорируется.
- **Блокировка времени владельцем** — команда Bookings: в одной транзакции отменяет пересекающиеся брони (T10) и вставляет строку `kind = OwnerBlock`. Тот же exclusion constraint защищает оба случая.

### A2. Место (Matches)

Место — это просто «игрок в составе». Денег у места нет.

```mermaid
stateDiagram-v2
    [*] --> Taken: S1 игрок вошёл в матч
    Taken --> Left: S2 игрок вышел
    Taken --> Removed: S3 капитан удалил
    Taken --> Released: S4 бронь отменена или истекла
```

| № | Переход | Модуль и триггер | Guard |
| --- | --- | --- | --- |
| S1 | — → `Taken` | Matches: `CreateMatch` (место 1 капитана), `JoinMatch` (открытый матч), `ApproveJoinRequest` (матч по заявке), `AcceptInvite` (по ссылке) | у игрока нет активного места в матче; рейтинг в диапазоне (кроме входа по ссылке); есть свободный `seat_no` (под блокировкой строки матча); до начала матча |
| S2 | `Taken` → `Left` | Matches, команда `LeaveMatch` | не капитан; до начала матча |
| S3 | `Taken` → `Removed` | Matches, команда капитана `RemovePlayer` | удаляемый не капитан; до начала матча |
| S4 | `Taken` → `Released` | Matches, события `BookingCancelledV1`, `BookingExpiredV1` | — |

- **Капитан** не выходит из матча: либо `TransferCaptaincy` другому игроку с местом, затем выход, либо `CancelMatch` (T9).
- **Два капитана при делении на стороны:** сторона A — капитан матча, капитана стороны B назначает капитан матча (по умолчанию первый в списке стороны B) (F6).
- **Статус матча** (`Active`, `Finished`, `Cancelled`) следует за бронью: матч создаётся `Active` вместе с местом капитана, `Finished` по `BookingCompletedV1`, `Cancelled` по `BookingCancelledV1` или `BookingExpiredV1`.

## B. Sequence-диаграммы

Закрашенная стрелка — синхронный HTTP-вызов, открытая — интеграционное событие через outbox. Команды между модулями — только событиями; чтение — через read-only фасады (`I{Module}Queries`). Клиент, обогнавший событие, получает 409 `{Module}.NotReady` и повторяет до трёх раз с паузой 300 мс.

### B1. Hold и создание матча

```mermaid
sequenceDiagram
    autonumber
    participant App as App (капитан)
    participant B as Bookings
    participant M as Matches
    participant A as Access
    App->>B: POST /bookings/holds (fieldId, period, requestId)
    Note over B: INSERT Held, exclusion constraint, таймер HoldExpired
    B-->>App: 201 bookingId, price (информация), holdExpiresAt
    B-)M: SlotHeldV1
    Note over M: копия брони для CreateMatch
    Note over App: капитан заполняет форму матча, до 10 мин
    alt создал матч вовремя
        App->>M: POST /matches (bookingId, capacity, access, requestId)
        Note over M: guard копия брони Held и held_by = капитан
        Note over M: матч Active, место 1 Taken (капитан)
        M-->>App: 201 matchId
        M-)B: MatchCreatedV1
        Note over B: T2 Held → Confirmed
        B-)M: BookingConfirmedV1
        M-)A: SeatTakenV1 (капитан)
        Note over A: билет капитана
    else не успел
        Note over B: таймер HoldExpired на hold_expires_at + 60 с, T3 Held → Expired
        B-)M: BookingExpiredV1
        Note over M: если матч успели создать — S4 места Released, матч Cancelled
    end
```

### B2. Вход в открытый матч по заявке

Место выдаётся при одобрении, а не при подаче заявки, поэтому неодобренные заявки места не занимают.

```mermaid
sequenceDiagram
    autonumber
    participant Pl as App (игрок)
    participant Cap as App (капитан)
    participant M as Matches
    participant A as Access
    Pl->>M: POST /matches/{id}/join-requests
    Note over M: guard рейтинг в диапазоне, нет активного места
    M-->>Pl: 201 заявка Pending
    Cap->>M: POST /join-requests/{id}/approve
    Note over M: блокировка строки матча, свободный seat_no
    Note over M: S1 место Taken
    M-->>Cap: 204
    M-)A: SeatTakenV1
    Note over A: билет выпущен (или Pending до селфи, F20)
```

Открытый матч без заявок (`access = Open`) — то же без шага одобрения. Закрытый матч — по ссылке-приглашению (`AcceptInvite`, F18), рейтинговый фильтр на неё не действует.

### B3. Счёт, спор, рейтинг

Рейтинг меняется один раз, по `MatchResultFinalizedV1`, каким бы путём счёт ни стал финальным. Счёт принимается только от капитана стороны, чей вход подтверждён (`CheckInConfirmedV1`, копия в Matches). Если за 72 ч счёт не ввёл никто — `NoResult`, рейтинг не меняется (F7). Рейтинг меняется только у вошедших по QR и только при равном числе вошедших в составах (F21).

```mermaid
sequenceDiagram
    autonumber
    participant CA as Капитан A
    participant CB as Капитан B
    participant Adm as Админ
    participant B as Bookings
    participant M as Matches
    participant R as Players
    Note over B: таймер BookingEnded, T8 Confirmed → Completed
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
    Note over R: только вошедшие по QR, равные составы, rating_changes UNIQUE (player_id, match_id), K в k_factor
    R-)M: PlayerRatingChangedV1
    Note over M: копия рейтинга для фильтра открытых матчей
```

## D. Интеграционные события

В каждом событии есть `EventId`, `OccurredAt` и `Version` агрегата; в таблицах они опущены. Notifications подписан на всё, что видит пользователь.

| Событие | Producer | Ключевые поля | Consumers |
| --- | --- | --- | --- |
| `SlotHeldV1` | Bookings | `BookingId`, `FieldId`, `OwnerId`, `HeldBy`, `PeriodStart`, `PeriodEnd`, `PriceMinor`, `HoldExpiresAt` | Matches: копия брони для `CreateMatch` |
| `BookingExpiredV1` | Bookings | `BookingId` | Matches: S4, матч `Cancelled` |
| `BookingConfirmedV1` | Bookings | `BookingId` | Matches: копия статуса |
| `BookingCancelledV1` | Bookings | `BookingId`, `Reason` | Matches: S4, матч `Cancelled`. Access: отзывает билеты |
| `BookingCompletedV1` | Bookings | `BookingId`, `OwnerId` | Matches: матч `Finished`, ждёт счёт |
| `MatchCreatedV1` | Matches | `MatchId`, `BookingId`, `CaptainId` | Bookings: T2 |
| `SeatTakenV1` | Matches | `SeatId`, `MatchId`, `BookingId`, `PlayerId`, `Source` (Captain, Join, Request, Invite) | Access: выпускает билет |
| `SeatReleasedV1` | Matches | `SeatId`, `BookingId`, `PlayerId`, `Reason` (Left, Removed, Cancelled) | Access: отзывает билет |
| `MatchCancelledByCaptainV1` | Matches | `MatchId`, `BookingId`, `CaptainId` | Bookings: T9 |
| `MatchResultFinalizedV1` | Matches | `MatchId`, `BookingId`, `ScoreA`, `ScoreB`, `SideA[]`, `SideB[]`, `Source` (Agreed, Timeout, Admin, NoResult), `FinalizedAt` | Players: Elo (F21). Teams: опционально |
| `CheckInConfirmedV1` | Access | `CheckInId`, `BookingId`, `PlayerId`, `Method` (Qr, Manual), `ConfirmedAt` | Matches: отметка явки. Players: вход по QR для рейтинга |
| `PlayerRatingChangedV1` | Players | `PlayerId`, `Rating` | Matches: копия рейтинга |
| `PlayerSelfieAcceptedV1` | Players | `PlayerId`, `Status` (AutoChecked, ManualReview) | Access: выпускает отложенный билет |

**Билет и селфи (F20).** Access выпускает билет по `SeatTakenV1`, только если у игрока статус селфи `AutoChecked` или `ManualReview`. Иначе билет `Pending` и становится `Issued` по `PlayerSelfieAcceptedV1`.

### Идемпотентность consumers

Inbox Wolverine ловит повтор одного сообщения в коротком окне. От повтора бизнес-факта защищают ключи в базе:

| Consumer | Чем защищён |
| --- | --- |
| Bookings и Matches, переходы | условный `UPDATE ... WHERE status = <ожидаемый>`; 0 строк — переход уже сделан |
| Access, выпуск билета | `tickets.seat_id` UNIQUE |
| Players, Elo | `rating_changes (player_id, match_id)` UNIQUE |

## E. Таблицы и ограничения

Статусы хранятся строкой (`HasConversion<string>()`), частичные индексы — через `HasFilter`, `EXCLUDE` и триггеры — через `migrationBuilder.Sql`. На строках со статусом `xmin` — concurrency token. Нужен PostgreSQL 15+.

### E1. Bookings

```sql
CREATE EXTENSION IF NOT EXISTS btree_gist;  -- bootstrap-миграция Api, один раз

CREATE TABLE bookings.bookings (
    id              uuid        PRIMARY KEY,
    field_id        uuid        NOT NULL,
    owner_id        uuid        NOT NULL,
    kind            text        NOT NULL CHECK (kind IN ('Match', 'OwnerBlock')),
    held_by         uuid,
    period          tstzrange   NOT NULL,
    status          text        NOT NULL CHECK (status IN ('Held', 'Confirmed', 'Completed', 'Expired', 'Cancelled')),
    cancel_reason   text        CHECK (cancel_reason IN ('ByCaptain', 'ByOwner', 'ByAdmin')),
    price_minor     bigint      NOT NULL CHECK (price_minor >= 0),   -- информация, оплата на поле
    hold_expires_at timestamptz,
    version         bigint      NOT NULL DEFAULT 1 CHECK (version >= 1),   -- растёт на каждом переходе; это Version в событиях
    created_at      timestamptz NOT NULL,
    updated_at      timestamptz NOT NULL,
    CONSTRAINT ck_period_shape CHECK (NOT isempty(period) AND lower_inc(period) AND NOT upper_inc(period)),
    CONSTRAINT ck_cancel_reason CHECK ((status = 'Cancelled') = (cancel_reason IS NOT NULL)),
    CONSTRAINT ck_match_fields CHECK (kind <> 'Match' OR num_nonnulls(held_by, hold_expires_at) = 2),
    CONSTRAINT ex_bookings_no_overlap EXCLUDE USING gist (field_id WITH =, period WITH &&)
        WHERE (status IN ('Held', 'Confirmed', 'Completed'))
);

-- не больше одного hold на игрока
CREATE UNIQUE INDEX ux_bookings_one_hold_per_player ON bookings.bookings (held_by) WHERE status = 'Held';

-- таймер HoldExpired, гашение просроченных в HoldSlot, метрика «зависшие брони»
CREATE INDEX ix_bookings_hold_expiry ON bookings.bookings (hold_expires_at) WHERE status = 'Held';

-- идемпотентность команд; такая же таблица в Matches и Access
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

**Ленивое гашение.** Истёкший hold не блокирует слот: `HoldSlot` в своей транзакции сначала переводит в `Expired` просроченные `Held` (`hold_expires_at <= now`) **этого поля и этого игрока**, затем вставляет свою строку. Иначе таймер, который срабатывает на 60 с позже, оставил бы ложный `SlotTaken` или `HoldAlreadyActive`. Каждая погашенная бронь публикует `BookingExpiredV1` через outbox в той же транзакции. Если вставка падает (`SlotTaken`), гашение откатывается: бронь погасит таймер.

**Таймер `HoldExpired`** меняет бронь только при `status = 'Held' AND hold_expires_at <= now`. `SlotHeldV1` и планирование `HoldExpired` идут через outbox в той же транзакции, что и вставка.

**Блокировки `HoldSlot`.** `pg_advisory_xact_lock(hashtext(<user_id>))`, затем `pg_advisory_xact_lock(hashtext('field:' || <field_id>))`. Блокировка поля выстраивает вставки на одно поле в очередь: иначе две пересекающиеся вставки ждут друг друга внутри проверки exclusion constraint и PostgreSQL отвечает `40P01`. Порядок «игрок, потом поле» одинаков у всех транзакций. Блокировка времени владельцем берёт ту же блокировку поля.

**Порядок guard'ов.** Сначала чтение `bookings.requests` (повтор успешного запроса получает сохранённый ответ), потом `min_lead_minutes` (`Bookings.TooCloseToStart`), потом блокировки и вставка.

**Цена и правила поля** принадлежат Fields. `HoldSlot` читает их через `IFieldsQueries` и копирует цену и `owner_id` в бронь.

**Идемпотентность.** Второй запрос с тем же `(user_id, request_id)` упирается в первичный ключ `bookings.requests` и возвращает сохранённый ответ (200); другой хеш — 409. Сохраняются только успешные ответы.

### E2. Matches

```sql
CREATE TABLE matches.matches (
    id             uuid        PRIMARY KEY,
    booking_id     uuid        NOT NULL UNIQUE,
    captain_id     uuid        NOT NULL,
    capacity       int         NOT NULL CHECK (capacity BETWEEN 2 AND 30),
    access         text        NOT NULL CHECK (access IN ('Closed', 'Open', 'OpenByRequest')),
    rating_min     int,
    rating_max     int,
    status         text        NOT NULL CHECK (status IN ('Active', 'Finished', 'Cancelled')),
    -- копия фактов брони из событий Bookings, для поиска и показа
    booking_status text        NOT NULL,
    starts_at      timestamptz NOT NULL,
    price_minor    bigint      NOT NULL,   -- информация для игроков
    CONSTRAINT ck_rating_range CHECK (rating_min <= rating_max),
    UNIQUE (id, capacity)
);

CREATE TABLE matches.seats (
    id             uuid        PRIMARY KEY,
    match_id       uuid        NOT NULL,
    match_capacity int         NOT NULL,
    seat_no        int         NOT NULL,
    player_id      uuid        NOT NULL,
    status         text        NOT NULL CHECK (status IN ('Taken', 'Left', 'Removed', 'Released')),
    source         text        NOT NULL CHECK (source IN ('Captain', 'Join', 'Request', 'Invite')),
    created_at     timestamptz NOT NULL,
    FOREIGN KEY (match_id, match_capacity) REFERENCES matches.matches (id, capacity),
    CONSTRAINT ck_seat_no CHECK (seat_no BETWEEN 1 AND match_capacity)
);

-- один игрок на номер места
CREATE UNIQUE INDEX ux_seats_taken  ON matches.seats (match_id, seat_no)   WHERE status = 'Taken';
-- одно активное место на игрока в матче
CREATE UNIQUE INDEX ux_seats_player ON matches.seats (match_id, player_id) WHERE status = 'Taken';

-- приглашения по ссылке (F18)
CREATE TABLE matches.invites (
    id                uuid        PRIMARY KEY,
    match_id          uuid        NOT NULL REFERENCES matches.matches (id),
    created_by        uuid        NOT NULL,
    token_hash        bytea       NOT NULL UNIQUE,
    short_code        text        NOT NULL UNIQUE,   -- 6–8 символов, для ввода после установки
    requires_approval boolean     NOT NULL DEFAULT false,
    expires_at        timestamptz NOT NULL,          -- не позже начала матча
    revoked_at        timestamptz,
    created_at        timestamptz NOT NULL
);
```

Вместимость гарантирует пара `ck_seat_no` + `ux_seats_taken`. Свободный номер выбирается под `SELECT ... FOR UPDATE` строки матча, поэтому входы в один матч идут по очереди. Ссылка-приглашение показывает только страницу матча; токен хранится хешем.

### E3. Access: билеты и check-ins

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
CREATE UNIQUE INDEX ux_tickets_one_per_seat ON access.tickets (seat_id) WHERE status IN ('Pending', 'Issued');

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

-- к каким комплексам допущен сотрудник; заполняется по событиям Fields
CREATE TABLE access.staff_assignments (
    staff_id   uuid NOT NULL,
    complex_id uuid NOT NULL,
    PRIMARY KEY (staff_id, complex_id)
);

-- вход засчитывается один раз и только после подтверждения сотрудником
CREATE UNIQUE INDEX ux_check_ins_one_entry ON access.check_ins (booking_id, player_id) WHERE status = 'Confirmed';
```

Сканирование создаёт строку `Scanned`, входом она не считается. Сотрудник сверяет человека и переводит её в `Confirmed` или `Rejected`. Ручной впуск — только игрока с местом `Taken` в матче, строка сразу `Confirmed` с `method = 'Manual'` и причиной не короче 5 символов. При билете `Pending` (нет селфи) вход невозможен ни по QR, ни вручную.

### E4. Players: поля, нужные правилам F20, F21

Профиль создаётся после первого входа (экран M-05), контракт — `docs/api/players.yaml`. Уже в базе: поля профиля, `selfie_status`, `selfie_updated_at`, `rating_changes`. Ждут Matches и Access: `selfie_entry_confirmations`, `qr_entries`.

- `experience` (`Rare`, `Regular`, `Club`), `rating` int, `rated_matches` int;
- `selfie_status` (`None`, `AutoChecked`, `ManualReview`, `Rejected`), `selfie_updated_at`, `selfie_entry_confirmations` int;
- `rating_changes.k_factor smallint` рядом с уникальным ключом `(player_id, match_id)`;
- `players.qr_entries (booking_id, player_id)`: входы по QR из `CheckInConfirmedV1` для рейтинга.

## F. Решения

| № | Вопрос | Решение |
| --- | --- | --- |
| F6 | Второй капитан | Сторона A — капитан матча, капитана стороны B назначает капитан матча при делении |
| F7 | Счёт не ввёл никто | `NoResult` через 72 ч, рейтинг не меняется. Счёт принимается только от капитана с подтверждённым входом |
| F10 | Кого впускать вручную | Только игрока с местом `Taken` в этом матче |
| F11 | Клиент обгоняет событие | Read-only фасады для чтения; команды между модулями — событиями; 409 `NotReady` с повтором — страховка |
| F12 | `held_by` устаревает | Bookings не использует `held_by` для прав после создания; отмена капитаном — через Matches (T9) |
| F14 | Кто владеет процессом | Временем и бронью владеет Bookings, блокировка времени — строка `OwnerBlock` в Bookings |
| F18 | Ссылка-приглашение | Капитан создаёт ссылку; приглашённый входит и занимает свободное место (`AcceptInvite`). Если включено «после моего подтверждения», создаётся заявка. Рейтинговый фильтр на ссылку не действует |
| F20 | Селфи | Снимается только в приложении. Билет выдаётся только при статусе `AutoChecked` или `ManualReview`. Пока автоматической проверки нет, загруженное фото получает `ManualReview`. Пересъёмка закрыта за 2 ч до матча |
| F21 | Рейтинг | Старт 1100 / 1200 / 1300 по опыту. Первые 10 рейтинговых матчей K = 48, затем 24. Меняется только у вошедших по QR и при равных составах. До 10 рейтинговых матчей API отдаёт всем, и админу, `rating: null`, `isNew: true`: старт выдал бы опыт. Не больше двух «Yeni» в открытом матче |
| F23 | Оплата (24 дек.) | Онлайн-оплаты нет. Цена — информация, оплата на поле. Убраны Payments, ledger, возвраты, сбор, доплата капитана, `Bundle`, корпоративные балансы и лимиты (F1–F5, F8, F9, F13, F15–F17, F19) |
| F24 | Подтверждение брони (24 дек.) | Бронь `Confirmed`, когда капитан создал матч. Hold 10 мин только на заполнение формы |
| F25 | Вход (24 дек.) | Свой модуль Identity вместо Keycloak: номер +994 и 6-значный код, JWT 15 мин, refresh 30 дней с ротацией. Роли `Player`, `Owner`, `Staff`, `CompanyHr`, `Admin`. SİMA не используется. Смена номера и проверка «это вы?» (бывший F22) — не в первой версии |

### Не в первой версии

- Смена номера телефона, проверка нового устройства, бюджет SMS.
- Подписка Teams на результат матча.
- Стороны и счёт матча (`match_sides`, `score_reports`) и заявки на вход — DDL добавить до API этих экранов.
