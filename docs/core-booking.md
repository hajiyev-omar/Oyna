# Oyna: ядро бронирования — состояния, события, таблицы

25 дек. 2026 · онлайн-оплаты нет, бронь подтверждается созданием матча, вход — свой модуль Identity; дедлайн сбора вернулся, правила Matches уточнены (F26–F33). 26 дек.: Access — билет TOTP, персонал, неявки, блокировка (F34–F41). 27 дек.: час для игры чемпионата (T12, T13, F52, F53). 1 янв. 2027: панель владельца — T10, T14, закрытое время (F54–F60). 2 янв.: настройки комплексов и полей (F61–F65).

> Источник истины для Bookings, Matches и Access. Правила кода и границ модулей — в `CLAUDE.md`. Контракты — `docs/api/matches.yaml` (hold и матч), `docs/api/access.yaml` (билет, сканер, персонал), `docs/api/owner.yaml` (календарь, свои брони, отмена, закрытие), `docs/api/auth.yaml` (вход).

## Основа

**Онлайн-оплаты нет.** Цена — только информация: копируется в бронь при hold, показывается игрокам, оплачивается на поле. Модуля Payments, ledger, возвратов и группового сбора нет.

| Модуль | Владеет | Решает |
| --- | --- | --- |
| Bookings | слот, статус брони, hold, конец периода | истёк ли hold, подтверждена ли бронь, отмена |
| Matches | матч, места, капитан, заявки, приглашения, дедлайн сбора, счёт | кому выдать место, собран ли матч, когда счёт финален |
| Access | билеты, входы, персонал комплексов, неявки | впустить ли игрока, была ли неявка |

Два правила:

1. **Таймер — подсказка, состояние — истина.** Каждый таймер — durable scheduled message Wolverine. Обработчик делает условный `UPDATE ... WHERE status = ...` и ничего не делает, если строк 0.
2. **Бронь подтверждается созданием матча.** Hold (10 мин) живёт, только пока капитан заполняет форму матча. Матч создан → бронь `Confirmed`. Не успел → `Expired`, слот свободен.

### Настройки платформы

Первые восемь строк задаёт админ на A-16 (модуль Settings, `docs/api/settings.yaml`), остальные — секции конфигурации модулей. Новое значение действует только на новые брони и матчи: созданные хранят свои.

| Настройка | Значение | Где используется |
| --- | --- | --- |
| `hold_minutes` | 10 | `bookings.hold_expires_at` |
| `min_lead_minutes` | 60 | guard `HoldSlot`; не меньше `hold_minutes` + 45, иначе дедлайн сбора окажется после начала |
| `active_match_limit` | 2 | hold и любое получение места: места игрока в незаконченных матчах плюс его живой hold (F26). Лимит игрока, а не матча: читается текущее значение |
| `free_cancellation_hours` | 24 | `matches.free_leave_until`: выход без отметки, отмена полного матча |
| `gather_lead_hours`, `gather_min_minutes` | 3 ч, 30 мин | `gather_deadline = max(начало − 3 ч, создание + 30 мин)` |
| `entry_opens_minutes` | 30 | `matches.entry_opens_at`, начало срока билета в Access |
| `score_timeout_hours` (`secondCaptainHours`) | 24 | таймер ответа второго капитана в Matches |
| `no_result_hours` | 72 | таймер матча без счёта в Matches |
| `dispute_window`, `offline_entry_wait` | 24 ч, 24 ч | `Matches:DisputeWindow`, `Matches:OfflineEntryWait`: сроки до записи рейтинга (B3). В Development по 1 мин, чтобы показать изменение рейтинга; неявок через 6 ч тогда ещё нет |
| `rating_penalty` | 20 | поздний уход и неявка (F45) |
| `dispute_due_hours` | 48 | срок ответа модератора, только на экране |
| `auto_block_no_shows` | 3 | неявок за 30 дней до автоматической блокировки; читается при каждой новой неявке |
| `no_show_block_days` | 7 | длина автоматической блокировки (M-08b) |
| `no_show_delay_hours` | 6 | неявки пишутся через столько часов после матча: входы без интернета успевают прийти |
| `code_period_seconds`, `code_drift_steps` | 15, 1 | код билета: снимок экрана живёт не больше 30 с |
| `scan_ttl_minutes` | 5 | подтвердить вход можно столько после сканирования |
| `timer_grace_seconds` | 60 | сдвиг таймера hold |
| `otp_ttl_minutes`, `otp_max_attempts` | 5, 5 | время жизни и попытки одного SMS-кода |
| `otp_resend_seconds` | 60 | пауза между кодами на номер |
| `otp_per_phone_hour` | 5 | кодов на номер в час |
| `otp_failed_per_phone_hour` | 10 | неверных вводов на номер в час |
| `otp_per_ip_minute` | задаёт конфиг | лимит запросов кода и проверки с одного IP |
| `selfie_retake_lock_hours` | 2 | запрет пересъёмки перед матчем (F20) |
| `rating_start_rare`, `_regular`, `_club` | 1100, 1200, 1300 | стартовый рейтинг (F21) |
| `rating_k_new`, `rating_k_regular`, `rating_new_matches` | 48, 24, 10 | скорость изменения (F21) |
| `max_newbies_per_open_match` | 2 | «Yeni», вошедших из открытого списка (F21) |

### Таймеры

| Таймер | Модуль | Срабатывает | Переход |
| --- | --- | --- | --- |
| `HoldExpired` | Bookings | `hold_expires_at + 60 с` | T3 |
| `BookingEnded` | Bookings | конец периода | T8 |
| `GatheringEnded` | Matches | `gather_deadline + 60 с` | не собран → матч `Cancelled (NotGathered)` |
| `ScoreTimeout` | Matches | первый счёт + 24 ч + 60 с | второй капитан молчит → счёт принят |
| `NoResult` | Matches | конец матча + 72 ч + 60 с | счёта нет ни от кого → `NoResult` |
| `ResultFinal` | Matches | `rating_at` + 60 с | `Accepted` без открытых споров → `Final` |
| `NoShowCheck` | Access | конец матча + 6 ч | факты неявок, затем блокировка (F38) |

## A. Машина состояний

### A1. Бронь (Bookings)

```mermaid
stateDiagram-v2
    [*] --> Held: T1 HoldSlot
    Held --> Confirmed: T2 капитан создал матч
    Held --> Expired: T3 hold истёк
    Confirmed --> Completed: T8 конец периода
    Confirmed --> Cancelled: T9 капитан, матч не собран / T10 владелец, админ
    Held --> Cancelled: T10 владелец, админ / T11 игрок отпустил
    [*] --> Confirmed: T12 час для игры чемпионата
    Confirmed --> Cancelled: T13 игру перенесли или час не нужен
    [*] --> Confirmed: T14 своя бронь владельца
    Expired --> [*]
    Cancelled --> [*]
    Completed --> [*]
```

| № | Переход | Модуль и триггер | Guard |
| --- | --- | --- | --- |
| T1 | — → `Held` | Bookings, команда `HoldSlot` | exclusion constraint по слоту; у игрока нет другой брони в `Held`; активных матчей меньше `active_match_limit`, и ни один не пересекается по времени; до начала не меньше `min_lead_minutes` |
| T2 | `Held` → `Confirmed` | Bookings, событие `MatchCreatedV1` | `status = Held`. Срок hold не проверяется: его проверил `CreateMatch` под теми же блокировками, что и `HoldSlot` (E2). Бронь, у которой уже есть матч, T3 не трогает, поэтому матч не теряет слот, даже если событие опоздало |
| T3 | `Held` → `Expired` | Bookings, таймер `HoldExpired` или ленивое гашение в `HoldSlot` | `status = Held AND hold_expires_at <= now` и у брони нет матча (`IMatchesQueries`) |
| T8 | `Confirmed` → `Completed` | Bookings, таймер `BookingEnded` | `status = Confirmed` |
| T9 | `Held`, `Confirmed` → `Cancelled (ByCaptain` или `NotGathered)` | Matches отменяет матч и публикует `MatchCancelledV1`; Bookings меняет статус | правила проверил Matches |
| T10 | `Held`, `Confirmed` → `Cancelled (ByOwner` или `ByAdmin)` | Bookings, команда владельца (отмена или закрытие времени), менеджера (только своя бронь) или админа | до начала; поле принадлежит владельцу; не игра чемпионата; матч ещё не отменён (`IMatchesQueries`). Под блокировкой поля |
| T11 | `Held` → `Cancelled (ByCaptain)` | Bookings, команда `ReleaseHold` («Geri» на M-15) | hold свой, матча нет |
| T12 | — → `Confirmed`, `kind = Championship` | Bookings, событие `GameSlotRequestedV1` | под блокировкой поля: час свободен, поле открыто, номер запроса больше последнего. Старый час той же игры освобождается в той же транзакции (T13) |
| T13 | `Confirmed` → `Cancelled (ByAdmin)` | Bookings, перенос в T12 или событие `GameSlotReleasedV1` | это час той же игры, номер запроса больше последнего |
| T14 | — → `Confirmed`, `kind = Own` | Bookings, команда владельца или менеджера | под блокировкой поля: час свободен и не закрыт, комплекс открыт (цена не нужна), начало не раньше текущего получаса и не дальше 60 дней |

Номера T4–T7 убраны вместе со сбором денег; остальные сохранены, чтобы ссылки не съехали.

- **Игра чемпионата** — не матч: у брони нет `held_by` и hold, мест и билетов нет. Админ просит час в Championships, Bookings отвечает `GameSlotTakenV1` или `GameSlotRefusedV1`. При отказе старый час остаётся за игрой. У каждой игры свои номера запросов, `bookings.game_slots` хранит последний: повтор и опоздавшее сообщение ничего не меняют, даже если отмена обогнала запрос.
- **Отмена побеждает.** `MatchCreatedV1` к отменённой или истёкшей брони игнорируется.
- **Один исход T10.** Капитан (T9), таймер `GatheringEnded` и снятие заблокированного капитана берут блокировку поля до строки матча, как и владелец. Каждая сторона спрашивает другую: Bookings — не отменён ли матч, Matches — не отменена ли бронь. Поэтому событие отмены всегда догоняет только своё решение. Второй получает 409 `Bookings.AlreadyCancelled` (капитан — `Matches.NotActive`), повтор того же человека — 204.
- **Закрытое время** — строка `bookings.closings`, а не бронь. Всё, что занимает час (T1, T12, T14), под блокировкой поля проверяет действующие закрытия; триггер `tr_bookings_not_closed` — гарантия. Поэтому час, который освободился внутри закрытого периода позже, остаётся закрытым.

### A2. Место (Matches)

Место — это просто «игрок в составе». Денег у места нет.

```mermaid
stateDiagram-v2
    [*] --> Taken: S1 игрок вошёл в матч
    Taken --> Left: S2 игрок вышел
    Taken --> Removed: S3 капитан удалил
    Taken --> Released: S4 бронь отменена или истекла
    Taken --> Blocked: S5 игрок заблокирован
```

| № | Переход | Модуль и триггер | Guard |
| --- | --- | --- | --- |
| S1 | — → `Taken` | Matches: `CreateMatch` (место 1 капитана), `JoinMatch` (открытый матч или приглашение), `AcceptRequest`, `JoinByInvite` (ссылка, код), `WriteInFriend` (капитан вписал друга) | у игрока нет места в матче; лимит активных матчей, нет матча в то же время; рейтинг в диапазоне и не больше двух «Yeni» (только из открытого списка); есть свободный `seat_no` (под блокировкой строки матча); до начала матча |
| S2 | `Taken` → `Left` | Matches, команда `LeaveMatch` | не капитан; до начала матча; ещё не вошёл на поле (`IAccessQueries`, под блокировкой игрока). После `free_leave_until` место помечается `is_late`; следующий вошедший занимает его первым и пишется в `replaced_by_seat_id`. Изменение рейтинга — вместе со счётом |
| S3 | `Taken` → `Removed` | Matches, команда капитана `RemovePlayer` | удаляемый не капитан; до начала матча; ещё не вошёл |
| S4 | `Taken` → `Released` | Matches: отмена капитаном, таймер `GatheringEnded`, события `BookingCancelledV1`, `BookingExpiredV1` | — |
| S5 | `Taken` → `Blocked` | Matches, событие `UserBlockedV1` с `RemoveFromMatches` | матч начинается позже, чем сейчас, и раньше конца блокировки; игрок ещё не вошёл. Матч капитана переходит к вошедшему первым, а если больше никого нет — `Cancelled (ByAdmin)` |

- **Капитан** не выходит из матча: либо `TransferCaptaincy` другому игроку с местом, затем выход, либо `CancelMatch` (T9). После `free_leave_until` полный матч или матч, который был полным в это время (`was_full_late`), отменить нельзя.
- **Два капитана при делении на стороны:** сторона A — капитан матча, капитана стороны B назначает капитан матча (F6). Капитанство ушло игроку стороны B — деление сбрасывается.
- **Статус матча** (`Active`, `Finished`, `Cancelled`): создаётся `Active` вместе с местом капитана, `Finished` по `BookingCompletedV1`. `Cancelled` — сразу, если отменяет Matches (капитан, дедлайн), или по `BookingCancelledV1` и `BookingExpiredV1`.

### A3. Дедлайн сбора (Matches)

`gather_deadline = max(начало − 3 ч, создание + 30 мин)`, хранится в матче. Таймер `GatheringEnded` под блокировкой строки матча считает свободные места:

| Свободно мест | Был полным после `free_leave_until` | Итог |
| --- | --- | --- |
| 0 | — | матч идёт дальше |
| 1–2 | да | матч идёт дальше, места открыты для замены |
| 1–2 | нет | `Cancelled (NotGathered)`, слот свободен |
| 3 и больше | — | `Cancelled (NotGathered)`, слот свободен |

- Пока таймер не сработал, войти можно и после дедлайна: состояние — истина. После начала матча таймер ничего не делает.
- Выход после дедлайна матч не отменяет.
- В матче с `was_full_late` место, которое последним занимал удалённый капитаном игрок, пустым не считается: иначе капитан обошёл бы запрет отмены.
- «Был полным после `free_leave_until`» — флаг `was_full_late`: ставится, когда матч заполнился после этого срока или когда после него кто-то ушёл из полного матча. Если `free_leave_until` уже прошёл при создании, считается любое заполнение.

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
    Note over App: капитан заполняет форму матча, до 10 мин
    alt создал матч вовремя
        App->>M: POST /matches (bookingId, access, requestId)
        Note over M: блокировки игрока и поля, как в HoldSlot
        M->>B: IBookingsQueries.GetHoldAsync — Held, свой, не истёк
        Note over M: матч Active, место 1 Taken (капитан), таймер GatheringEnded
        M-->>App: 201 matchId
        M-)B: MatchCreatedV1
        Note over B: T2 Held → Confirmed, таймер BookingEnded
        M-)A: SeatTakenV1 (капитан)
        Note over A: билет капитана
    else не успел
        Note over B: таймер HoldExpired на hold_expires_at + 60 с, T3 Held → Expired
        B-)M: BookingExpiredV1
        Note over M: матча нет, делать нечего. Если он всё же есть — S4, матч Cancelled (HoldExpired)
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
    Pl->>M: POST /matches/{id}/join
    Note over M: guard рейтинг в диапазоне, нет активного места
    M-->>Pl: 200 RequestSent
    Cap->>M: POST /matches/{id}/requests/{playerId}/accept
    Note over M: блокировки игрока и строки матча, лимит игрока, свободный seat_no
    Note over M: S1 место Taken. Последнее место — остальные заявки Closed
    M-->>Cap: 204
    M-)A: SeatTakenV1
    Note over A: билет выпущен (или Pending до селфи, F20)
```

Открытый матч без заявок (`access = Open`) — то же без шага одобрения. Закрытый матч — по ссылке, коду или личному приглашению (F18): место сразу, рейтинговый фильтр не действует.

### B3. Счёт, спор, рейтинг

Контракт — `docs/api/results.yaml`. Рейтинг меняется один раз на матч, по `MatchResultFinalizedV1`, каким бы путём счёт ни стал финальным. Компенсирующих строк нет: рейтинг ждёт, пока результат нельзя изменить.

```mermaid
stateDiagram-v2
    [*] --> AwaitingScores: матч закончился
    AwaitingScores --> OneSubmitted: счёт одной стороны
    AwaitingScores --> Accepted: 72 ч без счёта (NoResult)
    OneSubmitted --> Accepted: тот же счёт (Agreed) или 24 ч тишины (Timeout)
    OneSubmitted --> Disputed: другой счёт
    Accepted --> Disputed: вошедший игрок оспорил за 24 ч
    Disputed --> Accepted: решение админа (Admin или NoResult)
    AwaitingScores --> Accepted: спор о человеке, решение NoResult
    OneSubmitted --> Accepted: спор о человеке, решение NoResult
    Accepted --> Final: прошёл срок и нет открытых споров
```

- **Кто вводит.** Капитан стороны. Если он не вошёл на поле — тот из вошедших игроков стороны, чьё место создано раньше всех. Вход по QR или вручную. Проверяется в момент отправки: офлайн-входы приходят позже. Отправленный счёт не меняется. Второй капитан видит, что счёт отправлен, но не сам счёт.
- **Никто из стороны не вошёл** — сторона молчит. Не вошёл никто или нет деления на стороны — счёта нет, через 72 ч `NoResult`.
- **Срок рейтинга** `rating_at` = позже из двух: принятие счёта + `dispute_window`, конец матча + `offline_entry_wait`. После решения админа и для `NoResult` остаётся только второе. Ко второму сроку пришли все офлайн-входы: Access не принимает их позже 24 ч после входа.
- **Споры.** `Score` — один на матч: сам, когда счета разные, или от вошедшего игрока. `Person` («bu o deyildi») — один на игрока, от конца матча до `Final`. Пока открыт любой спор, `Final` не наступает.
- **Решение** — одно на спор, с причиной: счёт A, счёт B, без результата; для `Person` — отклонить или без результата. Решение «без результата» закрывает остальные споры матча. Админ, у которого было место в матче, решать не может.

```mermaid
sequenceDiagram
    autonumber
    participant CA as Капитан A
    participant CB as Капитан B
    participant Adm as Админ
    participant B as Bookings
    participant M as Matches
    participant Acc as Access
    participant R as Players
    Note over B: таймер BookingEnded, T8 Confirmed → Completed
    B-)M: BookingCompletedV1
    Note over M: матч Finished, AwaitingScores, таймер NoResult
    CA->>M: POST /matches/{id}/score 5-3
    M->>Acc: кто вошёл (IAccessQueries)
    Note over M: OneSubmitted, таймер ScoreTimeout
    alt B ввёл тот же счёт
        CB->>M: POST /matches/{id}/score 5-3
        Note over M: Accepted (Agreed), таймер ResultFinal
    else B ввёл другой счёт
        CB->>M: POST /matches/{id}/score 4-4
        Note over M: Disputed, спор открыт
        Adm->>M: POST /admin/disputes/{id}/decide ScoreA
        Note over M: Accepted (Admin)
    else B молчит 24 ч
        Note over M: ScoreTimeout, guard OneSubmitted, Accepted (Timeout)
    end
    Note over M: ResultFinal, guard Accepted, срок прошёл, споров нет → Final
    M->>Acc: входы и неявки
    M-)R: MatchResultFinalizedV1
    Note over R: rating_changes UNIQUE (player_id, match_id)
```

**Elo (F21).** Рейтинг стороны — среднее видимых рейтингов вошедших; «Yeni» считаются как среднее видимых рейтингов матча (1200, если таких нет): иначе видимое изменение выдало бы скрытый рейтинг. `E = 1 / (1 + 10^((Rb − Ra) / 400))`, `Δ = round(K · (S − E))`, S = 1, 0,5 или 0. Меняется у вошедших по QR и только при равном числе вошедших на сторонах; впущенные вручную входят в это число.

**Штрафы** по 20 очков, рейтинговым матчем не считаются, действуют и при `NoResult`: поздний уход, если место не заняли и игрок не вернулся, и неявка (F38). Матч с `was_full_late`, отменённый дедлайном сбора, тоже берёт штраф за поздний уход: событие уходит сразу, с `Source = NotGathered`. При других отменах штрафа нет.

## D. Интеграционные события

В каждом событии есть `EventId`, `OccurredAt` и `Version` агрегата; в таблицах они опущены. Notifications подписан на всё, что видит пользователь.

| Событие | Producer | Ключевые поля | Consumers |
| --- | --- | --- | --- |
| `SlotHeldV1` | Bookings | `BookingId`, `FieldId`, `OwnerId`, `HeldBy`, `PeriodStart`, `PeriodEnd`, `PriceMinor`, `HoldExpiresAt` | Пока никто: `CreateMatch` читает бронь через `IBookingsQueries` |
| `BookingExpiredV1` | Bookings | `BookingId` | Matches: S4, если матч есть |
| `BookingCancelledV1` | Bookings | `BookingId`, `Reason`; для T10 `Note` (текст для игроков) или `ClosingReason` (Repair, OwnUse, Other) | Matches: S4, матч `Cancelled` и хранит причину; билеты отзывает `SeatReleasedV1` каждого места |
| `BookingCompletedV1` | Bookings | `BookingId`, `OwnerId` | Matches: матч `Finished`, ждёт счёт. Access: таймер `NoShowCheck` |
| `MatchCreatedV1` | Matches | `MatchId`, `BookingId`, `CaptainId` | Bookings: T2 |
| `SeatTakenV1` | Matches | `SeatId`, `MatchId`, `BookingId`, `PlayerId`, `Source` (Captain, Join, Request, Invite, WrittenIn), `FieldId`, `StartsAt`, `EndsAt`, `EntryOpensAt` | Access: выпускает билет |
| `SeatReleasedV1` | Matches | те же без `Source`, `Reason` (Left, Removed, Blocked, Cancelled) | Access: отзывает билет, при любой причине. Может прийти раньше `SeatTakenV1` |
| `MatchCancelledV1` | Matches | `MatchId`, `BookingId`, `Reason` (ByCaptain, NotGathered) | Bookings: T9 |
| `MatchResultFinalizedV1` | Matches | `MatchId`, `BookingId`, `ScoreA`, `ScoreB`, `SideA[]`, `SideB[]`, `Source` (Agreed, Timeout, Admin, NoResult, NotGathered), `LateLeavers[]`, `NoShows[]`; в сторонах — кто вошёл и как (Qr, Manual) | Players: Elo (F21) и штрафы. Teams: позже |
| `PlayerSelfieAcceptedV1` | Players | `PlayerId`, `Status` (AutoChecked, ManualReview) | Access: выпускает отложенный билет |
| `StaffChangedV1` | Access | `StaffId`, `Phone`, `UserId`, `ChangedBy` | Identity: спрашивает `IAccessQueries` и выдаёт или снимает `Staff`; аккаунта нет — создаёт |
| `NoShowLimitReachedV1` | Access | `PlayerId`, `NoShows` | Identity: блокирует на 7 дней, запись в журнал без админа |
| `UserBlockedV1` | Identity | `UserId`, `BlockedUntil`, `RemoveFromMatches` | Matches: S5 |
| `GameSlotRequestedV1` | Championships | `GameId`, `FieldId`, `StartsAt`, `EndsAt`; `Version` — номер запроса, так же в трёх следующих | Bookings: T12 |
| `GameSlotReleasedV1` | Championships | `GameId` | Bookings: T13 |
| `GameSlotTakenV1` | Bookings | `GameId`, `BookingId` | Championships: время игры новое |
| `GameSlotRefusedV1` | Bookings | `GameId`, `Reason` (SlotTaken, FieldNotSuitable, OutsideOpeningHours, TooFarAhead) | Championships: время игры прежнее |
| `FieldDetailsChangedV1` | Fields | `ComplexId`, `FieldId`, `Version` — номер настроек комплекса или поля | Matches: предстоящие матчи получают новые название, адрес и точку. Championships: названия в предстоящих играх. Данные берут из `IFieldsQueries` под блокировкой, под которой их копируют: Matches — поля, Championships — чемпионата. Поэтому порядок событий не важен |
| `GameResultChangedV1` | Championships | `GameId`, `TeamA`, `TeamB`, `ScoreA`, `ScoreB` (`null` — игра не считается); `Version` — номер результата | Teams: рейтинг команд |

**Билет и селфи (F20).** Access выпускает билет по `SeatTakenV1`, только если у игрока статус селфи `AutoChecked` или `ManualReview`. Иначе билет `Pending` и становится `Issued` по `PlayerSelfieAcceptedV1`.

### Идемпотентность consumers

Inbox Wolverine ловит повтор одного сообщения в коротком окне. От повтора бизнес-факта защищают ключи в базе:

| Consumer | Чем защищён |
| --- | --- |
| Bookings и Matches, переходы | условный `UPDATE ... WHERE status = <ожидаемый>`; 0 строк — переход уже сделан |
| Access, выпуск и отзыв билета | `tickets.seat_id` UNIQUE: отзыв, пришедший первым, сразу пишет отозванный билет |
| Access, неявки | `no_shows (match_id, player_id)` |
| Identity, роли и автоблокировка | строка журнала с id события |
| Matches, результат | строка `results` под блокировкой матча: таймер ничего не делает, если состояние уже другое |
| Players, Elo | `rating_changes (player_id, match_id)` UNIQUE |
| Bookings, час игры | `game_slots.request_no`: номер не больше последнего — уже сделано |
| Teams, Elo | `rating_changes (team_id, match_id, result_no)` UNIQUE; номер не больше последнего — уже учтено |

## E. Таблицы и ограничения

Статусы хранятся строкой (`HasConversion<string>()`), частичные индексы — через `HasFilter`, `EXCLUDE` и триггеры — через `migrationBuilder.Sql`. На строках со статусом `xmin` — concurrency token. Нужен PostgreSQL 15+.

### E1. Bookings

```sql
CREATE EXTENSION IF NOT EXISTS btree_gist;  -- bootstrap-миграция Api, один раз

CREATE TABLE bookings.bookings (
    id              uuid        PRIMARY KEY,
    number          bigint      GENERATED ALWAYS AS IDENTITY,   -- для людей: #B-80001
    field_id        uuid        NOT NULL,
    owner_id        uuid        NOT NULL,
    kind            text        NOT NULL CHECK (kind IN ('Match', 'Own', 'Championship')),
    held_by         uuid,
    period          tstzrange   NOT NULL,
    status          text        NOT NULL CHECK (status IN ('Held', 'Confirmed', 'Completed', 'Expired', 'Cancelled')),
    cancel_reason   text        CHECK (cancel_reason IN ('ByCaptain', 'NotGathered', 'ByOwner', 'ByAdmin')),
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

-- час игры чемпионата: последний запрос и его бронь (T12, T13)
CREATE TABLE bookings.game_slots (
    game_id    uuid   PRIMARY KEY,
    request_no bigint NOT NULL CHECK (request_no >= 0),
    booking_id uuid   UNIQUE REFERENCES bookings.bookings (id)
);

-- клиент своей брони: только для владельца и менеджеров, никогда в событиях, логах и ответах requests
CREATE TABLE bookings.own_bookings (
    booking_id     uuid PRIMARY KEY REFERENCES bookings.bookings (id),
    series_id      uuid NOT NULL,      -- даты одного повтора
    customer_name  text NOT NULL,
    customer_phone text,
    note           text
);

-- закрытое время; undone_at — владелец открыл его снова
CREATE TABLE bookings.closings (
    id         uuid        PRIMARY KEY,
    field_id   uuid        NOT NULL,
    period     tstzrange   NOT NULL,
    reason     text        NOT NULL CHECK (reason IN ('Repair', 'OwnUse', 'Other')),   -- её видят игроки
    comment    text,                                                                   -- его не видят
    created_by uuid        NOT NULL,
    created_at timestamptz NOT NULL,
    undone_at  timestamptz,
    CONSTRAINT ex_closings_no_overlap EXCLUDE USING gist (field_id WITH =, period WITH &&) WHERE (undone_at IS NULL)
);

-- журнал владельца, менеджера и админа, только добавление: строка на каждую отмену и каждое закрытие
CREATE TABLE bookings.actions (
    id         uuid        PRIMARY KEY,
    action     text        NOT NULL CHECK (action IN ('OwnBookingCreated', 'BookingCancelled', 'TimeClosed', 'ClosingUndone')),
    actor_id   uuid        NOT NULL,
    role       text        NOT NULL CHECK (role IN ('Owner', 'Manager', 'Admin')),
    booking_id uuid        REFERENCES bookings.bookings (id),
    target     text        CHECK (target IN ('Match', 'Hold', 'Own')),   -- что отменили
    closing_id uuid        REFERENCES bookings.closings (id),            -- отмена через закрытие
    reason     text,
    at         timestamptz NOT NULL
);
```

**Ленивое гашение.** Истёкший hold не блокирует слот: `HoldSlot` в своей транзакции сначала переводит в `Expired` просроченные `Held` (`hold_expires_at <= now`) **этого поля и этого игрока**, у которых нет матча, затем вставляет свою строку. Иначе таймер, который срабатывает на 60 с позже, оставил бы ложный `SlotTaken` или `HoldAlreadyActive`. Каждая погашенная бронь публикует `BookingExpiredV1` через outbox в той же транзакции. Если вставка падает (`SlotTaken`), гашение откатывается: бронь погасит таймер.

**Таймер `HoldExpired`** меняет бронь только при `status = 'Held' AND hold_expires_at <= now`. `SlotHeldV1` и планирование `HoldExpired` идут через outbox в той же транзакции, что и вставка.

**Блокировки `HoldSlot`.** `pg_advisory_xact_lock(hashtext(<user_id>))`, затем `pg_advisory_xact_lock(hashtext('field:' || <field_id>))`. Ключи общие для Bookings и Matches (`Common.Data.Locks`). Блокировка поля выстраивает вставки на одно поле в очередь: иначе две пересекающиеся вставки ждут друг друга внутри проверки exclusion constraint и PostgreSQL отвечает `40P01`. Порядок «игрок, потом поле, потом строка матча» одинаков у всех транзакций. Своя бронь, отмена и закрытие времени берут ту же блокировку поля.

**Порядок guard'ов.** Сначала чтение `bookings.requests` (повтор успешного запроса получает сохранённый ответ), потом `min_lead_minutes` (`Bookings.TooCloseToStart`), потом правила поля из `IFieldsQueries`, среди них предел в 60 дней вперёд, тот же, что у поиска: ночь последнего дня поля ещё можно взять (`Bookings.TooFarAhead`), потом блокировки и вставка.

**Цена и правила поля** принадлежат Fields. `HoldSlot` читает их через `IFieldsQueries` и копирует цену и `owner_id` в бронь. Читает дважды: до транзакции, чтобы отказать сразу, и ещё раз под блокировкой поля — этот ответ решает. Так же T12 и T14. Fields меняет часы работы, выключатель и формат поля под блокировкой строки комплекса, потом его полей по возрастанию id. Поэтому после сохранения в закрытый час или на выключенное поле не попадёт ни одна бронь.

**Идемпотентность.** Второй запрос с тем же `(user_id, request_id)` упирается в первичный ключ `bookings.requests` и возвращает сохранённый ответ (200); другой хеш — 409. Сохраняются только успешные ответы.

### E2. Matches

```sql
CREATE TABLE matches.matches (
    id                   uuid        PRIMARY KEY,
    booking_id           uuid        NOT NULL UNIQUE,
    captain_id           uuid        NOT NULL,
    capacity             int         NOT NULL CHECK (capacity BETWEEN 2 AND 30),   -- из формата поля: 5x5 = 10
    access               text        NOT NULL CHECK (access IN ('Closed', 'Open', 'OpenByRequest')),
    rating_min           int,
    rating_max           int,
    needed_position      text,                   -- подсказка и фильтр, не запрет
    status               text        NOT NULL CHECK (status IN ('Active', 'Finished', 'Cancelled')),
    cancel_reason        text        CHECK (cancel_reason IN ('ByCaptain', 'NotGathered', 'ByOwner', 'ByAdmin', 'HoldExpired')),
    cancel_note          text,                   -- что написал владелец или админ; видят игроки
    closing_reason       text,                   -- Repair, OwnUse, Other: владелец закрыл время
    starts_at            timestamptz NOT NULL,
    ends_at              timestamptz NOT NULL,
    price_minor          bigint      NOT NULL,   -- информация для игроков
    -- копия поля для списка, поиска и расстояния: field_id, field_name, complex_name, address, district, location, format, indoor
    -- настройки, с которыми матч создан
    gather_deadline      timestamptz NOT NULL,
    free_leave_until     timestamptz NOT NULL,
    entry_opens_at       timestamptz NOT NULL,
    second_captain_hours int         NOT NULL,
    no_result_hours      int         NOT NULL,
    was_full_late        boolean     NOT NULL,   -- был полным после free_leave_until (A3)
    invite_code          text        NOT NULL UNIQUE,
    side_b_captain_id    uuid,
    split_at             timestamptz,            -- деление подтверждено
    version              bigint      NOT NULL,
    CONSTRAINT ck_rating_range CHECK (num_nonnulls(rating_min, rating_max) <> 1 AND rating_min <= rating_max),
    CONSTRAINT ck_gather_deadline CHECK (gather_deadline < starts_at),
    UNIQUE (id, capacity)
);

CREATE TABLE matches.seats (
    id                  uuid        PRIMARY KEY,
    match_id            uuid        NOT NULL,
    match_capacity      int         NOT NULL,
    seat_no             int         NOT NULL,
    player_id           uuid        NOT NULL,
    status              text        NOT NULL CHECK (status IN ('Taken', 'Left', 'Removed', 'Released')),
    source              text        NOT NULL CHECK (source IN ('Captain', 'Join', 'Request', 'Invite', 'WrittenIn')),
    was_new             boolean     NOT NULL,    -- «Yeni» в момент входа, для лимита двух
    side                text        CHECK (side IN ('A', 'B')),
    created_at          timestamptz NOT NULL,
    ended_at            timestamptz,
    is_late             boolean     NOT NULL,
    replaced_by_seat_id uuid        REFERENCES matches.seats (id),
    FOREIGN KEY (match_id, match_capacity) REFERENCES matches.matches (id, capacity),
    CONSTRAINT ck_seat_no CHECK (seat_no BETWEEN 1 AND match_capacity),
    CONSTRAINT ck_ended CHECK ((status = 'Taken') = (ended_at IS NULL)),
    CONSTRAINT ck_late CHECK ((NOT is_late OR status = 'Left') AND (replaced_by_seat_id IS NULL OR is_late))
);

-- один игрок на номер места
CREATE UNIQUE INDEX ux_seats_taken  ON matches.seats (match_id, seat_no)   WHERE status = 'Taken';
-- одно активное место на игрока в матче
CREATE UNIQUE INDEX ux_seats_player ON matches.seats (match_id, player_id) WHERE status = 'Taken';

-- заявка игрока или личное приглашение, одна строка на пару; ответ удаляет строку
CREATE TABLE matches.open_joins (
    match_id   uuid        NOT NULL REFERENCES matches.matches (id),
    player_id  uuid        NOT NULL,
    kind       text        NOT NULL CHECK (kind IN ('Request', 'Invitation')),
    is_closed  boolean     NOT NULL,             -- заявка закрыта, потому что матч заполнился (M-21c)
    created_by uuid        NOT NULL,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (match_id, player_id)
);
```

Вместимость гарантирует пара `ck_seat_no` + `ux_seats_taken`. Свободный номер выбирается под `SELECT ... FOR UPDATE` строки матча, поэтому входы в один матч идут по очереди. Ссылка-приглашение показывает только страницу матча.

**Блокировки.** Порядок один у всех: игрок → поле → строка матча. Игрока блокирует всё, что даёт ему место или hold: иначе два параллельных входа в разные матчи обходят лимит. Игрока и поле блокирует `CreateMatch`, поэтому он не пересекается с ленивым гашением. Таймер, выход и отмена берут только строку матча.

**Результат и споры (B3).** Всё меняется под блокировкой строки матча. Файлы лежат в `IFileStorage`.

```sql
CREATE TABLE matches.results (
    match_id      uuid        PRIMARY KEY REFERENCES matches.matches (id),
    status        text        NOT NULL CHECK (status IN ('AwaitingScores', 'OneSubmitted', 'Disputed', 'Accepted', 'Final')),
    source        text        CHECK (source IN ('Agreed', 'Timeout', 'Admin', 'NoResult')),
    score_a       int,                              -- только принятый счёт
    score_b       int,
    no_result_at  timestamptz NOT NULL,
    answer_until  timestamptz,
    dispute_until timestamptz,
    rating_at     timestamptz,
    finalized_at  timestamptz,
    CONSTRAINT ck_source CHECK ((status IN ('Accepted', 'Final')) = (source IS NOT NULL)),
    CONSTRAINT ck_score  CHECK (num_nonnulls(score_a, score_b) = CASE WHEN source IS NULL OR source = 'NoResult' THEN 0 ELSE 2 END),
    CONSTRAINT ck_final  CHECK ((status = 'Final') = (finalized_at IS NOT NULL))
);

-- счёт стороны, один и без правок
CREATE TABLE matches.score_reports (
    match_id  uuid NOT NULL REFERENCES matches.matches (id),
    side      text NOT NULL CHECK (side IN ('A', 'B')),
    player_id uuid NOT NULL,
    score_a   int  NOT NULL CHECK (score_a BETWEEN 0 AND 99),
    score_b   int  NOT NULL CHECK (score_b BETWEEN 0 AND 99),
    sent_at   timestamptz NOT NULL,
    PRIMARY KEY (match_id, side)
);

-- first и second: сторона A и B; для Person — кто открыл и о ком
CREATE TABLE matches.disputes (
    id               uuid        PRIMARY KEY,
    number           bigint      GENERATED ALWAYS AS IDENTITY UNIQUE,   -- D-311
    match_id         uuid        NOT NULL REFERENCES matches.matches (id),
    kind             text        NOT NULL CHECK (kind IN ('Score', 'Person')),
    opened_by        uuid        NOT NULL,
    opened_at        timestamptz NOT NULL,
    due_at           timestamptz NOT NULL,
    first_player_id  uuid,                          -- NULL: из стороны A никто не вошёл
    first_score_a    int, first_score_b int, first_text text,
    second_player_id uuid,                          -- NULL: из стороны B никто не вошёл
    second_score_a   int, second_score_b int, second_text text,
    asked_at         timestamptz,
    decision         text        CHECK (decision IN ('ScoreA', 'ScoreB', 'Rejected', 'NoResult')),
    decided_by       uuid, decided_at timestamptz, reason text
);
CREATE UNIQUE INDEX ux_disputes_score  ON matches.disputes (match_id) WHERE kind = 'Score';
CREATE UNIQUE INDEX ux_disputes_person ON matches.disputes (match_id, second_player_id) WHERE kind = 'Person';

CREATE TABLE matches.dispute_files (
    id           uuid   PRIMARY KEY,
    dispute_id   uuid   NOT NULL REFERENCES matches.disputes (id),
    player_id    uuid   NOT NULL,
    storage_key  text   NOT NULL UNIQUE,
    content_type text   NOT NULL,
    size_bytes   bigint NOT NULL,
    uploaded_at  timestamptz NOT NULL
);

CREATE TABLE matches.dispute_answers (
    dispute_id  uuid NOT NULL REFERENCES matches.disputes (id),
    player_id   uuid NOT NULL,
    answer      text NOT NULL CHECK (answer IN ('ScoreA', 'ScoreB', 'SamePerson', 'OtherPerson', 'DontKnow')),
    answered_at timestamptz NOT NULL,
    PRIMARY KEY (dispute_id, player_id)
);
```

`matches.admin_actions` — журнал решений и вопросов админа, только на добавление. Матчи, законченные до этапа 10, получили `Final` с `NoResult` без события.

### E3. Access: персонал, билеты, входы, неявки

```sql
-- кто работает в комплексе; строка не удаляется. user_id заполняется при первом запросе сканера по номеру телефона
CREATE TABLE access.staff (
    id             uuid        PRIMARY KEY,
    complex_id     uuid        NOT NULL,
    phone          text        NOT NULL,
    name           text        NOT NULL,
    role           text        NOT NULL CHECK (role IN ('Scanner', 'Manager')),
    user_id        uuid,
    added_at       timestamptz NOT NULL,
    removed_at     timestamptz,
    last_active_at timestamptz,
    version        int         NOT NULL
);
CREATE UNIQUE INDEX ux_staff_active ON access.staff (complex_id, phone) WHERE removed_at IS NULL;
-- access.staff_actions: журнал владельца, только добавление (триггер)

CREATE TABLE access.tickets (
    id             uuid        PRIMARY KEY,
    seat_id        uuid        NOT NULL UNIQUE,   -- и для отозванных: события приходят в любом порядке
    match_id       uuid        NOT NULL,
    booking_id     uuid        NOT NULL,
    field_id       uuid        NOT NULL,
    complex_id     uuid        NOT NULL,
    player_id      uuid        NOT NULL,
    status         text        NOT NULL CHECK (status IN ('Pending', 'Issued', 'Revoked')),
    starts_at      timestamptz NOT NULL,
    valid_from     timestamptz NOT NULL,
    valid_until    timestamptz NOT NULL,
    key_id         smallint,                       -- ключ, из которого выведен секрет; пуст, пока билет Pending
    revoke_reason  text        CHECK (revoke_reason IN ('Left', 'Removed', 'Blocked', 'Cancelled')),
    revoked_at     timestamptz,
    created_at     timestamptz NOT NULL,
    CONSTRAINT ck_validity CHECK (valid_from < valid_until),
    CONSTRAINT ck_ticket_key CHECK (CASE status WHEN 'Issued' THEN key_id IS NOT NULL WHEN 'Pending' THEN key_id IS NULL ELSE true END),
    CONSTRAINT ck_revoked CHECK ((status = 'Revoked') = (revoked_at IS NOT NULL) AND (status = 'Revoked') = (revoke_reason IS NOT NULL))
);

CREATE TABLE access.check_ins (
    id            uuid        PRIMARY KEY,
    match_id      uuid        NOT NULL,
    booking_id    uuid        NOT NULL,
    complex_id    uuid        NOT NULL,
    field_id      uuid        NOT NULL,
    player_id     uuid        NOT NULL,
    ticket_id     uuid        REFERENCES access.tickets (id),
    method        text        NOT NULL CHECK (method IN ('Qr', 'Manual')),
    status        text        NOT NULL CHECK (status IN ('Scanned', 'Confirmed', 'Rejected')),
    is_repeat     boolean     NOT NULL,            -- «yenə burax»: только запись, не второй вход
    is_offline    boolean     NOT NULL,
    manual_reason text        CHECK (manual_reason IN ('PhoneOff', 'NoPhone', 'CodeNotRead', 'Other')),
    comment       text,
    staff_id      uuid        NOT NULL REFERENCES access.staff (id),
    scanned_at    timestamptz NOT NULL,
    decided_at    timestamptz,
    CONSTRAINT ck_qr_has_ticket CHECK ((method = 'Qr') = (ticket_id IS NOT NULL)),
    CONSTRAINT ck_manual_reason CHECK ((method = 'Manual') = (manual_reason IS NOT NULL)),
    CONSTRAINT ck_comment CHECK (manual_reason <> 'Other' OR char_length(comment) >= 5),
    CONSTRAINT ck_decided CHECK ((status = 'Scanned') = (decided_at IS NULL))
);
-- вход засчитывается один раз и только после подтверждения сотрудником
CREATE UNIQUE INDEX ux_check_ins_one_entry ON access.check_ins (booking_id, player_id) WHERE status = 'Confirmed' AND NOT is_repeat;

CREATE TABLE access.no_shows (
    match_id    uuid        NOT NULL,
    player_id   uuid        NOT NULL,
    starts_at   timestamptz NOT NULL,
    recorded_at timestamptz NOT NULL,
    voided_at   timestamptz,                       -- вход без интернета пришёл позже
    block_id    uuid,                              -- событие блокировки, в которое неявка уже засчитана
    PRIMARY KEY (match_id, player_id)
);
```

**Сканирование** создаёт строку `Scanned`, входом она не считается. Сотрудник сверяет человека и переводит её в `Confirmed` или `Rejected`. Ручной впуск — только игрока с местом `Taken`, строка сразу `Confirmed` с причиной. Без фото вход невозможен ни по QR, ни вручную.

**Код билета.** TOTP (RFC 6238), 8 цифр, 15 с. Секрет = HMAC-SHA256(`Access:TicketKeys:{key_id}`, id билета), в базе его нет.

**Блокировки.** Подтверждение входа, ручной и офлайн-вход берут блокировку игрока (`Locks.LockPlayerAsync`) и под ней спрашивают Matches о месте. Выход, удаление и S5 берут ту же блокировку и под ней спрашивают Access о входе. Поэтому «вошёл» и «ушёл» одновременно невозможны, и билет, который ещё не отозван событием, никого не впустит.

**Права персонала** читаются из `access.staff` на каждом запросе. Роль `Staff` в токене открывает только сами адреса сканера.

### E4. Players: поля, нужные правилам F20, F21

Профиль создаётся после первого входа (экран M-05), контракт — `docs/api/players.yaml`. Уже в базе: поля профиля, `selfie_status`, `selfie_updated_at`, `rating_changes`. Ждёт рейтинга: `selfie_entry_confirmations`. `qr_entries` не нужен: входы хранит Access (`method`).

- `experience` (`Rare`, `Regular`, `Club`), `rating` int, `rated_matches` int;
- `selfie_status` (`None`, `AutoChecked`, `ManualReview`, `Rejected`), `selfie_updated_at`, `selfie_entry_confirmations` int;
- `rating_changes`: `kind` (`Start`, `Match`, `LateLeave`, `NoShow`), `k_factor smallint` только для `Match`, `was_new` (F46), уникальный ключ `(player_id, match_id)`;

## F. Решения

| № | Вопрос | Решение |
| --- | --- | --- |
| F6 | Второй капитан | Сторона A — капитан матча, капитана стороны B назначает капитан матча при делении |
| F7 | Счёт не ввёл никто | `NoResult` через 72 ч, Elo не меняется, штрафы остаются (F45). Кто вводит счёт — F42 |
| F10 | Кого впускать вручную | Только игрока с местом `Taken` в этом матче |
| F11 | Клиент обгоняет событие | Read-only фасады для чтения; команды между модулями — событиями; 409 `NotReady` с повтором — страховка |
| F12 | `held_by` устаревает | Bookings не использует `held_by` для прав после создания; отмена капитаном — через Matches (T9) |
| F14 | Кто владеет процессом | Временем и бронью владеет Bookings, закрытое время тоже (F57) |
| F18 | Ссылка-приглашение | Один код на матч (`OYN-` и 6 символов), он же в ссылке; капитан может его заменить. Хранится текстом: M-19 показывает его снова. По ссылке место сразу, без подтверждения и рейтингового фильтра; место не резервируется. Показать ссылку может любой игрок матча |
| F20 | Селфи | Снимается только в приложении. Билет выдаётся только при статусе `AutoChecked` или `ManualReview`. Пока автоматической проверки нет, загруженное фото получает `ManualReview`. Пересъёмка закрыта за 2 ч до матча |
| F21 | Рейтинг | Старт 1100 / 1200 / 1300 по опыту. Первые 10 рейтинговых матчей K = 48, затем 24. Меняется только у вошедших по QR и при равных составах. До 10 рейтинговых матчей API отдаёт всем, и админу, `rating: null`, `isNew: true`: старт выдал бы опыт. Диапазон рейтинга на «Yeni» не действует: отказ выдал бы старт. Из открытого списка их входит не больше двух |
| F23 | Оплата (24 дек.) | Онлайн-оплаты нет. Цена — информация, оплата на поле. Убраны Payments, ledger, возвраты, сбор, доплата капитана, `Bundle`, корпоративные балансы и лимиты (F1–F5, F8, F9, F13, F15–F17, F19) |
| F24 | Подтверждение брони (24 дек.) | Бронь `Confirmed`, когда капитан создал матч. Hold 10 мин только на заполнение формы |
| F25 | Вход (24 дек.) | Свой модуль Identity вместо Keycloak: номер +994 и 6-значный код, JWT 15 мин, refresh 30 дней с ротацией. Роли `Player`, `Owner`, `Staff`, `CompanyHr`, `Admin`. SİMA не используется. Смена номера и проверка «это вы?» (бывший F22) — не в первой версии |
| F26 | Лимит активных матчей (25 дек.) | Считает Matches по местам, а не Bookings по `held_by`: после передачи капитанства `held_by` устаревает. Матчи в одно время запрещены |
| F27 | Дедлайн сбора (25 дек.) | Правило вернулось без денег, см. A3. Исключение: до двух пустых мест, если матч был полным после `free_leave_until` |
| F28 | Матч читает бронь | `CreateMatch` спрашивает `IBookingsQueries` под общими блокировками. Копии брони, `booking_status` и `BookingConfirmedV1` нет |
| F29 | Скрытый рейтинг | Matches его не получает вообще: `IPlayersQueries` отдаёт `null`. Среднее стороны — только по видимым рейтингам, «Yeni» делятся поровну |
| F30 | Друг, вписанный капитаном | Только друг с профилем, его лимит действует. Уходит без отметки. После ухода — только личное приглашение |
| F31 | Удалённый игрок | Возвращается только по личному приглашению капитана |
| F32 | Деление на стороны | Когда матч полон или дедлайн прошёл. Разница не больше одного игрока. Вошедший позже попадает на меньшую сторону |
| F33 | Заявки | Матч заполнился — заявки закрыты (M-21c); когда место освободится, можно попросить снова |
| F34 | Код билета (26 дек.) | TOTP вместо подписи сервером: код меняется на телефоне без интернета. Снимок экрана живёт не больше 30 с, прямую трансляцию экрана ловит только сверка с фото. Офлайн-сканер держит секреты дня: впускать вручную сотрудник может и так |
| F35 | Персонал | Владеет Access, а не Fields: удаление действует со следующего запроса. Добавляет владелец по номеру, вход обычный по SMS. `Manager` тоже сканирует. Себя впустить нельзя |
| F36 | Повторный вход | После входа билет остаётся действующим; «yenə burax» пишет строку `is_repeat`, входом не считается |
| F37 | Офлайн-сканер | Входы отправляются позже, каждый со своим `RequestId`, до 24 ч. Второй вход того же игрока сохраняется как повторный. Уход, отмена и блокировка после загрузки списка офлайн не видны. Неотправленные входы удалённого сотрудника не принимаются |
| F38 | Неявка | Место `Taken` на конец матча и нет входа. Не считается: ушёл до начала (поздний уход наказывает рейтинг), удалён, вписан капитаном, заблокирован на начало; и если не впущен никто — поле не сканирует. Опоздавший офлайн-вход снимает неявку, блокировку снимает админ |
| F39 | Автоблокировка | `auto_block_no_shows` неявок за 30 дней → 7 дней. Считает Access, блокирует Identity. Засчитанные неявки второй раз не считаются. Более долгую блокировку не сокращает; админов не трогает |
| F40 | Блокировка и матчи | Освобождает места только в матчах, которые начинаются до её конца. Админ выбирает на A-08: убрать или оставить; оставленного можно впустить. Автоблокировка всегда убирает. Заблокированного нельзя принять или вписать |
| F41 | Вошёл — не уходит | После входа нельзя выйти, удалить игрока или передать матч с выходом |
| F42 | Кто вводит счёт (27 дек.) | Капитан стороны; не вошёл — вошедший игрок стороны, который раньше всех занял место. Один счёт от стороны, без правок |
| F43 | Рейтинг ждёт, а не исправляется | 24 ч на спор после принятия счёта и не раньше конца матча + 24 ч. После решения админа — только второй срок. Строки журнала не компенсируются |
| F44 | Кто вошёл | Matches спрашивает `IAccessQueries` под блокировкой матча; события `CheckInConfirmedV1` нет. Офлайн-входы после счёта учитываются: к `rating_at` пришли все |
| F45 | Штраф −20 | Поздний уход без замены и неявка; и без результата. Не берётся, если место заняли, игрок вернулся или матч отменили капитан, админ или владелец. Матч, который был полным поздно и не собрался к дедлайну, штраф берёт |
| F46 | «Yeni» и изменения | Изменения первых 10 матчей не показываются никогда: журнал хранит `was_new`. В «Bu ay» они тоже не входят |
| F47 | Спор после согласия | Любой вошедший игрок со своим счётом; вторая сторона — кто отправил её счёт. Один спор о счёте на матч |
| F48 | «Bu o deyildi» | Спор о вошедшем игроке, второе заявление — его. Блокировка — отдельный шаг на A-08 |
| F49 | Файлы спора | До 3 фото (10 МБ) и 1 видео (50 МБ) от стороны. Открывают автор и админ |
| F50 | Вопрос игрокам | Один ответ от каждого вошедшего; в споре о человеке обе его стороны не отвечают. Игроки видят числа без имён |
| F51 | Деление после начала | Если сторон ещё нет, капитан делит до конца матча, один раз |
| F52 | Игра чемпионата (27 дек.) | Своя сущность в Championships, а не матч: два состава вместо 10 мест, вместо команды может быть «?», счёт вводит админ, рейтинг игроков не меняется. Билетов и неявок нет, персонал впускает команды сам |
| F53 | Час игры | Берётся событиями в два шага (T12, T13). A-02 считает только брони матчей |
| F54 | Отмена владельцем (1 янв. 2027) | Только до начала, с причиной, её видят игроки. Рейтинг не меняется, неявок нет, вход в отменённый матч не даёт права на отзыв. Так же для админа |
| F55 | Кто что может | Владелец — всё в своих комплексах. Менеджер — календарь, числа, свои брони. Права персонала читаются из Access при каждом запросе |
| F56 | Своя бронь | Подтверждена сразу, до 8 недель подряд. Занятые даты не создаются и названы до сохранения. Клиент виден только владельцу и менеджерам |
| F57 | Закрытое время | Отдельная таблица, а не бронь: час, который освободился позже, остаётся закрытым. Владелец решает, отменить ли брони внутри. Открыть снова можно до конца периода, отменённое не возвращается |
| F58 | Игра чемпионата и владелец | Владелец её не отменяет и не закрывает: переносит только админ чемпионата |
| F59 | Час без цены | Не продаётся: нет в поиске, нельзя взять игроку и игре. Своя бронь в нём возможна |
| F60 | Отмены владельца | Считаются по журналу: матчи, в том числе через закрытие; свои брони и hold — нет |
| F61 | Часы работы (2 янв. 2027) | Меняет владелец, сразу. Короче — ничего не отменяется: матчи, hold, свои брони, игры и закрытия остаются, новое вне часов взять нельзя. Цены закрытых часов хранятся и снова действуют, когда часы вернулись |
| F62 | Выключенное поле | Не видно игрокам и не принимает ни hold, ни своих броней, ни игр. Что есть, остаётся; активный hold можно довести до матча |
| F63 | Формат и «закрытое/открытое» поля | Не меняются, пока есть предстоящие матчи, hold или игры: по ним игроки выбирали, а формат задаёт число мест |
| F64 | Данные комплекса | Название, адрес, район, точка и фото ждут решения админа одним изменением. До решения игроки видят старые |
| F65 | Новое поле | Без админа. Без цен его не видно, пока владелец не сохранит цены |

### Не в первой версии

- Смена номера телефона, проверка нового устройства, бюджет SMS.
- Подписка Teams на результат матча: матч не знает, что играли команды (игры чемпионатов рейтинг команд меняют).
- Отзывы и жалобы на игроков (M-27), уведомления о споре.
