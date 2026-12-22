# Виділений сервер (VPS, Docker)

Сервер — та сама гра без вікна. Він тримає лобі й бій, люди заходять за адресою `IP:7777` (або через список серверів, якщо він публічний).

## Що потрібно

- Linux VPS: 1 vCPU і 1 ГБ RAM вистачає на одну кімнату до 10 гравців. Відеокарта не потрібна.
- Відкритий **UDP 7777** у фаєрволі провайдера VPS (і `ufw allow 7777/udp`, якщо ufw увімкнений).
- Docker (`curl -fsSL https://get.docker.com | sh`) або без Docker, див. нижче.

## 1. Зібрати серверну версію

Варіант А, з релізу: у кожного тегу `v*` в Actions → Windows build є артефакт `NightArtillery-server-linux.zip`.
Розпакуй його в `build/server/` у репозиторії.

Варіант Б, самому (Godot 4.8 .NET з шаблонами експорту):

```bash
godot --headless --path game --export-release "Linux Server" ../build/server/NightArtillery.x86_64
```

## 2. Запустити в Docker

```bash
docker build -f server/Dockerfile -t night-artillery-server .
docker run -d --name na -p 7777:7777/udp --restart unless-stopped night-artillery-server
docker logs -f na        # що відбувається
```

Свої налаштування кімнати — аргументи після назви образу (вони замінюють стандартні):

```bash
docker run -d --name na -p 7777:7777/udp --restart unless-stopped night-artillery-server \
  --server --port 7777 --fill 8 --name "Кімната Влада" --map desert --time day
```

Або через compose (логи лишаються в томі між перезапусками):

```bash
docker compose -f server/compose.yaml up -d --build
```

## Без Docker

```bash
cd build/server && ./NightArtillery.x86_64 --headless -- --server --port 7777 --fill 6
```

Щоб працював після перезавантаження VPS, зроби systemd-сервіс з цією командою (`Restart=always`).

## Аргументи

| Аргумент | Що робить |
|---|---|
| `--port 7777` | UDP-порт |
| `--fill 6` | боти доповнюють кімнату до стількох гравців (2–10) |
| `--name "Назва"` | назва кімнати в списку |
| `--map forest\|desert\|mountains`, `--time night\|day` | карта за замовчуванням (лідер лобі може змінити) |
| `--password "слово"` | пускати тільки з паролем (його видно в списку процесів цього комп'ютера) |
| `--mode waves` | режим «Оборона» |
| `--difficulty recruit\|easy\|normal\|hard\|veteran` | міткість ботів |
| `--public IP:7777` | показувати сервер у публічному списку з цією адресою |

**Увага:** публічний список показує всім адресу сервера. Для VPS це нормально, для домашнього ПК — це твоя домашня IP.

## Офіційний сервер

Щоб сервер стояв у списку першим із позначкою «Офіційний», задай один і той самий довгий випадковий рядок у двох місцях:

1. Supabase → Edge Functions → Secrets → `NA_OFFICIAL_TOKEN`.
2. Змінна оточення `NA_OFFICIAL_TOKEN` на сервері гри (у `compose.yaml` розділ `environment`).

Не коміть цей рядок у git. Без нього сервер звичайний. Перед цим застосуй `supabase/schema.sql` і задеплой функцію `na`.

## Оновлення

Нова версія гри — нова серверна збірка: клієнти й сервер мають мати однаковий мережевий протокол, інакше
клієнт не підключиться. Розпакуй новий zip у `build/server/` і `docker compose -f server/compose.yaml up -d --build`.
