# SplitFlow API

Backend за приложение за споделяне на разходи. ASP.NET Core 10 Web API, EF Core, SQLite, JWT и Swagger UI.

## Стартиране

Изисква .NET 10 SDK. От папката на проекта:

```bash
dotnet restore
dotnet run
```

Отвори интерактивната документация на **http://127.0.0.1:5168/swagger**. Адресът `/swagger/v1/swagger.json` е машинно четимата OpenAPI спецификация.

SQLite файлът `splitflow.db` се създава автоматично. Засега таблиците се създават с EF Core `EnsureCreated`, което е удобно за локален MVP. При промени по моделите след като има реални данни, премини към EF Core migrations.

## Настройки и сигурност

Промени JWT ключа преди споделяне или публикуване. За локална машина използвай User Secrets, така че ключът да не стои в Git:

```bash
dotnet user-secrets init
dotnet user-secrets set "Jwt:Key" "put-a-random-secret-of-at-least-32-characters-here"
```

Източниците в `AllowedOrigins` в `appsettings.json` са примерни. Добави адреса, от който ще се сервира frontend-ът.

## API маршрути

Всички маршрути приемат и връщат JSON. Защитените маршрути изискват `Authorization: Bearer <token>`.

| Метод | Маршрут | Действие |
|---|---|---|
| POST | `/api/auth/register` | Регистрация |
| POST | `/api/auth/login` | Вход и JWT |
| GET/PUT | `/api/auth/me` | Профил |
| PUT | `/api/auth/me/password` | Смяна на парола |
| GET/POST | `/api/groups` | Моите групи / създаване |
| GET/PUT/DELETE | `/api/groups/{groupId}` | Детайли, преименуване, изтриване (създател) |
| GET/POST | `/api/groups/{groupId}/members` | Участници / добавяне по имейл (създател) |
| DELETE | `/api/groups/{groupId}/members/{userId}` | Премахване или напускане, ако няма финансова история |
| POST | `/api/groups/{groupId}/invitation-link` | JWT покана за 7 дни, по имейл или общ линк (създател) |
| POST | `/api/groups/invitations/accept` | Приемане на покана от влязъл потребител |
| GET/POST | `/api/groups/{groupId}/expenses` | История / нов разход |
| GET/PUT/DELETE | `/api/groups/{groupId}/expenses/{expenseId}` | Детайли, редакция или изтриване на разход |
| PUT/DELETE | `/api/groups/{groupId}/expenses/{expenseId}` | Редактиране / изтриване на разход |
| GET | `/api/groups/{groupId}/balances` | Баланси и план за уреждане с минимален брой преводи |
| GET/POST | `/api/groups/{groupId}/settlements` | История / запис на реално плащане |
| GET | `/api/dashboard` | Обобщение, разходи по месеци и категории |

## Основен сценарий

1. Изпрати `POST /api/auth/register`:

```json
{ "email": "ana@example.com", "displayName": "Ана", "password": "password123" }
```

2. Копирай `token` от отговора и натисни **Authorize** в Swagger UI. Там постави само стойността на токена. За frontend заявките използвай header `Authorization: Bearer <token>`.
3. Създай група с `POST /api/groups`:

```json
{ "name": "Море 2026" }
```

4. Създателят може да добави вече регистриран потребител чрез `POST /api/groups/{groupId}/members`:

```json
{ "email": "ivan@example.com" }
```

Или генерирай покана с `POST /api/groups/{groupId}/invitation-link`. Подай `{"email":"ivan@example.com"}` за покана, обвързана с имейл, или `{}` за общ линк. Отговорът съдържа JWT покана с валидност 7 дни. Сподели токена през frontend-а; поканеният влиза или се регистрира и изпраща токена към `POST /api/groups/invitations/accept`. Тази основа връща токена, но не изпраща имейли сама.

5. Добави разход. `splitType` е `equal`, `exact` или `percentage`. `paidById` и `shares[].userId` са ID-та от отговора на регистрацията или списъка с членове.

```json
{
  "description": "Вечеря",
  "category": "Храна",
  "amount": 60.00,
  "paidById": "GUID-на-платеца",
  "splitType": "equal",
  "shares": [
    { "userId": "GUID-на-участник-1" },
    { "userId": "GUID-на-участник-2" }
  ]
}
```

За `exact` подай `amount` за всеки дял и сборът трябва да е равен на разхода. За `percentage` подай `percent` за всеки участник и сбор 100. Разпределението се закръгля до стотинка, като остатъчните стотинки се разпределят детерминистично.

6. Извикай `GET /api/groups/{groupId}/balances`, за да видиш текущия нетен баланс и предложените преводи. Запиши плащане с `POST /api/groups/{groupId}/settlements`; API-то отказва плащане над текущия дълг.

## Правила

- Паричните стойности са `decimal` и се приемат до две цифри след десетичната запетая.
- Всеки API достъп до група проверява членството на сървъра.
- Създателят управлява групата и добавя членове. Създателят не може да бъде премахнат от групата.
- Член с разходи или плащания в историята не може да бъде премахнат, за да не се нарушат балансите.
- Предложеният план търси минимален брой преводи; задачата е комбинаторна, затова при много големи групи изчислението може да е по-бавно.
- Dashboard показва общите разходи на групите, в които участва текущият потребител; личният баланс се изчислява само от неговите дялове и плащания.
