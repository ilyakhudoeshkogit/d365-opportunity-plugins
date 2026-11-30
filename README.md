# D365 Sales: два плагина для Opportunity + 21 unit-тест без тенанта

Учебный пример по Dynamics 365 / Dataverse (C#). Пример из раздела 4.1 файла `dynamics365_prep.md` теперь собирается в DLL для регистрации, к нему добавлен второй плагин (PostOperation, async), а оба покрыты тестами, которые запускаются локально, без тенанта.

## Что внутри

| Плагин | Шаг | Что делает |
|---|---|---|
| `OpportunityEstimatedValueValidator` | Update · opportunity · **PreOperation (20)** · Sync · Filtering attributes: `estimatedvalue` · PreImage `PreImage` (estimatedvalue, description, name) | Если ожидаемая сумма выросла до порога или выше, а `description` пустое, — `InvalidPluginExecutionException`, сохранение откатывается. Отрицательную сумму не пускает. |
| `OpportunityFollowUpTaskCreator` | Create и Update · opportunity · **PostOperation (40)** · **Async** · PostImage `PostImage` (name, estimatedvalue, ownerid), для Update ещё PreImage `PreImage` (estimatedvalue) | Когда сделка впервые доходит до порога, создаёт владельцу Task «Проверить крупную сделку» со сроком через 2 дня. Перед созданием через `QueryExpression` проверяет, нет ли уже такой открытой задачи, чтобы не плодить дубли. |

Порог задаётся в **Unsecure configuration** шага строкой `threshold=10000`. Если строка пустая или с ошибкой, берётся 10 000: опечатка в конфиге не должна блокировать сохранение у всех пользователей.

```
src/Prep.Dynamics.Plugins/          net462 + Microsoft.CrmSdk.CoreAssemblies (DLL для Plugin Registration Tool)
tests/Prep.Dynamics.Plugins.Tests/  net8.0 + xUnit + Moq + Microsoft.PowerPlatform.Dataverse.Client
```

Тестовый проект подключает **те же .cs-файлы** плагина (`<Compile Include ... Link>`), а типы `Microsoft.Xrm.Sdk` берёт из `Dataverse.Client`. Поэтому тесты идут на .NET 8 в Linux/macOS/Windows, а в Dataverse загружается обычная сборка под .NET Framework 4.6.2. FakeXrmEasy не нужен: `IPluginExecutionContext` подменяется через Moq, а `IOrganizationService` — маленьким ручным фейком, который запоминает `Create` и возвращает заданный результат `RetrieveMultiple`.

## Как запустить

Нужен .NET SDK 8.

```bash
dotnet test                      # 21 тест, все зелёные
dotnet build -c Release          # src/.../bin/Release/net462/Prep.Dynamics.Plugins.dll
```

Перед регистрацией сборку нужно подписать: создай `key.snk` (в Visual Studio: Properties → Signing, или `sn -k key.snk`) и раскомментируй две строки в `Prep.Dynamics.Plugins.csproj`. `*.snk` добавлен в `.gitignore`, ключ в репозиторий не кладём.

## Что проверяют тесты

Validator (PreOperation):
- рост суммы выше порога без description → исключение с понятным текстом;
- description заполнили в этом же сохранении (есть в Target) → пропускаем;
- description уже был раньше (есть только в PreImage) → пропускаем. Типичная ошибка — смотреть только в Target;
- уменьшение суммы → пропускаем; отрицательная сумма → исключение;
- `Depth = 2` (вызов из другого плагина) → выходим, в trace пишем причину;
- порог из Unsecure config; разбор конфига, включая пустой и кривой.

FollowUpTask (PostOperation, async):
- Create крупной сделки → одна Task с правильными subject, regarding, ownerid и сроком (время подменяется, тест не зависит от часов);
- Update 8 000 → 12 000 (переход через порог) → задача создаётся;
- Update 15 000 → 18 000 (порог уже был пройден) → задачи нет, в базу даже не ходим;
- открытая задача уже есть → дубль не создаётся;
- Depth > 1, другая сущность (lead) → ничего не делаем;
- шаг зарегистрировали без PostImage → понятная ошибка «проверьте регистрацию», а не NullReferenceException.

## Что сказать на собеседовании (коротко)

- **Почему валидация в PreOperation, а задача в PostOperation async.** В PreOperation мы внутри транзакции: исключение откатывает сохранение, и пользователь видит текст ошибки. Задача — побочное действие: пользователю не нужно ждать её создания, а если она не создастся, сделка всё равно должна сохраниться. Поэтому шаг асинхронный и после записи.
- **Target / PreImage / PostImage.** В Target приходят только изменённые поля. Старые значения берём из PreImage, итоговую запись после сохранения — из PostImage. Отсюда и проверка «пересекли порог»: old < порог ≤ new.
- **Filtering attributes.** Validator срабатывает только при изменении `estimatedvalue`, а не на каждый Save.
- **Depth.** Защита от цепочек и циклов, когда плагин сам вызывает Update, а тот снова запускает плагин.
- **Идемпотентность.** Async-шаг могут повторить, и сумма может несколько раз пересечь порог. Поэтому перед `Create` идёт `RetrieveMultiple` по открытым задачам.
- **`CreateOrganizationService(context.UserId)`.** Работаем с правами пользователя, который запустил операцию, а не системного.
- **Unsecure config.** Порог меняется без пересборки DLL.
- **Как тестировал без среды.** Подменял `IServiceProvider` и контекст через Moq, а `IOrganizationService` — фейком. Проверял и сценарии отказа, и сценарии, где плагин ничего не должен делать.

Честно: это учебный пример, коммерческого проекта на Dynamics 365 пока нет. Код и тесты рабочие, регистрацию в живой среде сделаю, как только появится Dataverse (шаги — в `dynamics365_prep.md`, раздел 4.2).

## Регистрация (Plugin Registration Tool), кратко

1. Register New Assembly → `Prep.Dynamics.Plugins.dll` → Sandbox, Database.
2. Validator: Update / opportunity / PreOperation / Synchronous / Filtering: `estimatedvalue` / Image: Pre, имя `PreImage` (estimatedvalue, description, name).
3. FollowUp: два шага — Create и Update (Filtering: `estimatedvalue`) / PostOperation / **Asynchronous**. На оба шага PostImage `PostImage` (name, estimatedvalue, ownerid), на Update ещё PreImage `PreImage` (estimatedvalue).
4. Unsecure configuration (по желанию): `threshold=10000`.
5. Проверка: поднять сумму выше порога без описания — ошибка; заполнить описание — сохраняется, через несколько секунд в Activities появляется задача. Plugin Trace Log → All.
