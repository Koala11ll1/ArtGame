# Політика приватності · Privacy policy

> **ЧЕРНЕТКА.** Поля в `[квадратних дужках]` заповнює власник гри. Перед публічним релізом покажи текст юристу.
> **DRAFT.** Fields in `[brackets]` are for the owner to fill in. Have a lawyer read it before a public release.

Остання зміна / Last change: [дата / date]

---

## Українською

### Хто відповідає за дані
[Ім'я або назва студії], [країна], пошта для питань про дані: [адреса].

### Грати можна без акаунту
Одиночна гра, бої з ботами, гра в локальній мережі й підключення за адресою працюють без реєстрації. Тоді гра нічого
про тебе не надсилає, крім перевірки оновлень (див. нижче).

### Що ми зберігаємо, якщо ти створив акаунт
| Дані | Навіщо |
|---|---|
| Пошта | вхід, код підтвердження, відновлення пароля |
| Нік | щоб друзі тебе знайшли й бачили в грі |
| Пароль | тільки у вигляді хешу (scrypt із сіллю); сам пароль ми не знаємо |
| Токен сесії | тільки хеш; щоб не вводити пароль щоразу |
| Ігрові години, досягнення, вибраний вигляд бійців, час останнього входу | профіль, друзі бачать, що ти в грі |
| Список друзів і особисті повідомлення | функція друзів і чату |
| Внутрішній ключ гри | повернення в матч після обриву зв'язку |

Тимчасово:
- код з листа: до 15 хвилин;
- лічильники спроб входу (пошта або IP-адреса й час): до 1 години, щоб захищатись від підбору пароля.

Ми **не** зберігаємо відповіді на питання перед реєстрацією, платіжних даних, контактів телефону, точного місцезнаходження.

### Звіт про виліт

Після вильоту гра один раз питає, чи надіслати звіт. Без твоєї згоди нічого не надсилається. У звіті: текст помилки, версія гри,
операційна система та відеокарта; шлях до твоєї папки користувача замінюється на «~». Ні акаунт, ні e-mail не додаються;
IP-адреса використовується лише для обмеження частоти й стирається протягом години. Зберігаємо не більше 500 останніх звітів.

### Публічний список серверів
Якщо ти створюєш сервер і вмикаєш «показувати в списку», його назва, **IP-адреса й порт**, кількість гравців і версія
видно всім гравцям, поки сервер працює, і ще до 75 секунд після. Не вмикай це, якщо не хочеш показувати свою адресу.

### Де зберігаються дані
Supabase (база даних і серверні функції), регіон: [регіон проєкту Supabase]. Листи надсилає [поштовий сервіс / SMTP-провайдер].

### Перевірка оновлень
Під час запуску гра запитує GitHub, чи є нова версія. GitHub бачить твою IP-адресу, як при відкритті будь-якої сторінки.
Ми цих даних не отримуємо.

### Скільки зберігаємо
Поки існує акаунт. [Неактивні понад N років акаунти видаляються — вирішує власник.]

### Як видалити
У грі: меню → твій нік → «Видалити акаунт» → пароль. Видаляються акаунт, сесії, друзі й усі повідомлення в обидва боки.
Якщо не можеш увійти: напиши на [адреса] з пошти акаунта.

### Вік
Акаунт можна створити з 13 років. [Для ЄС, де вимагається, — з 16, або з дозволу батьків.]

### Твої права
Ти можеш дізнатися, які дані ми маємо, виправити їх, видалити або отримати копію. Напиши на [адреса].
Якщо ти в ЄС, можеш поскаржитись до свого органу із захисту даних.

---

## English

### Who is responsible
[Name or studio], [country], data questions: [address].

### You can play without an account
Single player, bots, LAN games and joining by address work without signing up. The game then sends nothing about you,
apart from the update check (see below).

### What we keep if you create an account
| Data | Why |
|---|---|
| Email | sign-in, confirmation code, password reset |
| Nick | so friends can find you and see you in game |
| Password | only as a salted scrypt hash; we never know the password |
| Session token | only its hash; so you do not type the password every time |
| Hours played, achievements, chosen soldier look, last seen | your profile; friends see that you are playing |
| Friends list and private messages | friends and chat |
| Internal game key | rejoining a match after a dropped connection |

Short-lived:
- the mailed code: up to 15 minutes;
- sign-in attempt counters (email or IP address and time): up to 1 hour, against password guessing.

We do **not** keep the answers to the questions before registering, payment data, phone contacts or precise location.

### Crash report

After a crash the game asks once whether to send a report. Nothing is sent without your yes. It holds the error text, game
version, operating system and video card; the path of your user folder is replaced with "~". No account or e-mail is attached;
the IP address is used only for rate limiting and is erased within an hour. At most the last 500 reports are kept.

### Public server list
If you host a server and turn on "show in the list", its name, **IP address and port**, player count and version are
visible to all players while it runs and for up to 75 seconds after. Leave it off if you do not want to show your address.

### Where the data is kept
Supabase (database and server functions), region: [Supabase project region]. Mail is sent by [mail service / SMTP provider].

### Update check
On start the game asks GitHub whether a new version exists. GitHub sees your IP address, as with any web page.
We do not receive this data.

### How long
As long as the account exists. [Accounts inactive for more than N years are deleted — owner decides.]

### How to delete
In game: menu → your nick → "Delete account" → password. This erases the account, its sessions, friends and all
messages both ways. If you cannot sign in, mail [address] from the account's email.

### Age
Accounts are for ages 13 and up. [16 in EU countries that require it, or with a parent's consent.]

### Your rights
You can ask what data we hold, correct it, delete it or get a copy. Mail [address].
In the EU you can also complain to your data protection authority.
