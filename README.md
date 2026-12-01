# SplitFlow

Приложение за споделяне на групови разходи. Backend-ът е ASP.NET Core Web API с EF Core и SQLite; интерфейсът използва същото API.

## Стартиране локално

Нужно е инсталирано .NET 10 SDK.

```bash
cd backend
dotnet restore
dotnet run
```

Отвори **http://127.0.0.1:5168/** за интерфейса или **http://127.0.0.1:5168/swagger** за Swagger. Базата `splitflow.db` се създава локално при първо стартиране и не трябва да се качва в GitHub.

## Структура

- `backend/` — ASP.NET Core API, SQLite база при локално стартиране и интерфейсът в `wwwroot/`.
- `frontend/` — същият API-базиран интерфейс, за самостоятелно обслужване по време на разработка. При локален сървър на порт 5500 настройката в `config.js` изпраща заявките към `http://127.0.0.1:5168`.

За публикуване промени `window.SPLITFLOW_API_BASE` в `frontend/config.js` към HTTPS адреса на API и добави адреса на frontend-а в `AllowedOrigins` на backend-а. Не използвай HTTP API от HTTPS сайт.

## Настройки

Локалният JWT ключ е само за Development. За друг ключ използвай .NET User Secrets, а при публикуване — защитена настройка на хостинг средата. Не качвай JWT ключове, SQLite файлове, реални потребителски данни или папки `bin/` и `obj/`.

Подробните маршрути и примери за API заявките са в [`backend/README.md`](backend/README.md).
