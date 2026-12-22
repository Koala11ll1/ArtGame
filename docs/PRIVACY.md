# Політика приватності · Privacy policy

> **ЧЕРНЕТКА.** Поля в `[квадратних дужках]` заповнює власник гри. Перед публічним релізом покажи текст юристу.
> **DRAFT.** Fields in `[brackets]` are for the owner to fill in. Have a lawyer read it before a public release.

Остання зміна / Last change: [дата / date]

---

## Українською

### Коротко
- Грати можна без акаунту. Реклами, аналітики й стеження в грі нема, дані ми не продаємо.
- Акаунт потрібен для друзів, чату з ними й збереження досягнень. Його можна видалити в самій грі.
- Коли ти граєш онлайн, власник сервера бачить твою IP-адресу. Часто це звичайний гравець, а не ми.

### Хто відповідає за дані
[Ім'я або назва студії], [країна], пошта для питань про дані: [адреса].
[Представник у ЄС, якщо юрист скаже, що він потрібен.]

### Якщо акаунту нема
Одиночна гра й бої з ботами нічого про тебе не надсилають. Мережа потрібна тільки тут:

| Коли | Хто бачить твою IP-адресу |
|---|---|
| Запуск гри на Windows: перевірка оновлень | GitHub |
| Сайт гри: сторінка й завантаження | GitHub |
| Екран мережевої гри: список публічних серверів | Supabase, де працює наш список |
| Гра на чужому сервері | власник цього сервера |

### Якщо ти створив акаунт

| Дані | Навіщо | Скільки зберігаємо |
|---|---|---|
| Пошта | вхід, код підтвердження, відновлення пароля | поки є акаунт |
| Нік | щоб друзі тебе знайшли й бачили в грі | поки є акаунт |
| Пароль | вхід; тільки хеш (scrypt із сіллю), сам пароль ми не знаємо | поки є акаунт |
| Токен сесії | щоб не вводити пароль щоразу; тільки хеш | до виходу, зміни пароля або видалення акаунту |
| Ігрові години, досягнення, вигляд бійців | профіль | поки є акаунт |
| Час останньої активності | показати друзям, що ти в грі | поки є акаунт |
| Друзі й запити в друзі | функція друзів | поки не видалиш друга або акаунт |
| Повідомлення друзям | чат | поки один із двох не видалить акаунт |
| Внутрішній ключ гри (сервери отримують лише похідний, у кожного свій) | повернутись у матч після обриву | поки є акаунт |
| Пошта, на яку просили код | підтвердити адресу | код діє 15 хвилин; запис лишається, доки код не використають, не замінять або не видалять акаунт |
| Пошта, IP-адреса або номер акаунту й час спроби | захист від підбору пароля та спаму | година, далі стираються при наступному зверненні будь-кого до сервісу |

Підстави обробки: виконання нашої угоди з тобою (акаунт, друзі, чат), наш законний інтерес у безпеці (лічильники спроб),
твоя згода (звіт про виліт). [Підтверджує юрист.]

Ми **не** збираємо платіжних даних, телефону, контактів, точного місцезнаходження. Відповіді на питання перед реєстрацією
не зберігаються й нікуди не надсилаються.

### Хто що бачить
- **Інші гравці:** нік, вигляд бійців, те, що ти пишеш у чаті матчу. Хто знає твій нік, може надіслати запит у друзі.
- **Друзі:** ще й чи ти в грі та скільки годин награв. Пошту не бачить ніхто з гравців.
- **Власник сервера, на якому ти граєш:** IP-адресу, нік, чат матчу й код для повернення в бій, дійсний тільки на його сервері. Ніки гравців записуються в журнал
  на його комп'ютері. Це незалежні люди, ми не контролюємо, що вони з цим роблять.
- **Ми:** повідомлення друзям зберігаються без наскрізного шифрування, тож технічно маємо до них доступ. Читаємо їх, лише
  якщо треба розібрати скаргу або цього вимагає закон.

- **Голосовий чат (штурм замку):** твій голос чують люди з твоєї групи. Він іде через комп'ютер власника сервера; гра його ніде не
  записує, але технічно власник сервера може його почути. Мікрофон увімкнений, лише коли в групі є інші люди або ти перевіряєш його в налаштуваннях;
  звук надсилається, поки тримаєш V (або коли говориш, якщо вибрав «Постійно»). Чат можна вимкнути зовсім.

Зв'язок з акаунтом іде через HTTPS. З'єднання з ігровим сервером під час матчу **не шифрується**: не пиши в чат матчу й не кажи в голосовий
паролів та іншого особистого.

### Якщо ти сам створюєш сервер
- Ті, хто підключається, бачать твою IP-адресу.
- Гра просить роутер відкрити порт (UPnP), поки сервер працює, щоб друзі могли зайти.
- Якщо ввімкнеш «показувати в списку», назва, **IP-адреса й порт**, кількість гравців, версія та чи йде бій стають видні всім.
  Запис зникає зі списку приблизно за 75 секунд після вимкнення сервера.

### Звіт про виліт
Після вильоту гра один раз питає, чи надіслати звіт. Без згоди нічого не надсилається. У звіті: текст помилки, версія гри,
операційна система й відеокарта. Шлях до твоєї папки користувача замінюється на «~». Акаунт і пошта не додаються.
Зберігаємо 500 останніх звітів.

### Що лежить на твоєму комп'ютері
Налаштування, нік, пошта, токен сесії й остання адреса сервера у файлі `settings.cfg`, а також журнали гри. Не надсилай
`settings.cfg` нікому: з токеном можна зайти у твій акаунт. Вихід з акаунту стирає пошту й токен.

### Кому передаємо дані
- **Supabase**: база даних і серверні функції, регіон [регіон проєкту Supabase]. Веде технічні журнали з IP-адресами [строк за тарифом].
- **[Поштовий сервіс]**: надсилає листи з кодом, бачить адресу й текст листа.
- Державним органам: лише якщо цього вимагає закон.

[Якщо дані покидають ЄС або Україну: на якій підставі.]

### Як видалити акаунт
У грі: меню → твій нік → «Видалити акаунт» → пароль. Одразу стираються акаунт, сесії, друзі й усі повідомлення в обидва боки.
Якщо не можеш увійти, напиши на [адреса] з пошти акаунту. У резервних копіях дані можуть лишатися ще до [строк за тарифом Supabase].

### Вік
Акаунт можна створити з [13] років. [У країнах, де закон вимагає більше, до 16, потрібна згода батьків.] Якщо дізнаємось, що
акаунт створила молодша дитина, видалимо його. Батьки можуть написати на [адреса].

### Твої права
Ти можеш дізнатися, які дані ми маємо, отримати копію, виправити, видалити, обмежити обробку або заперечити проти неї.
Напиши на [адреса], відповімо протягом місяця. Можеш поскаржитись: в Україні Уповноваженому Верховної Ради з прав людини,
в ЄС своєму органу із захисту даних.

### Якщо станеться витік
Якщо витік загрожуватиме тобі, повідомимо на пошту акаунту: що сталося, які дані зачепило й що робити.

### Зміни
Про важливі зміни попередимо в грі до того, як вони почнуть діяти. Попередні версії видно в історії цього файлу.

---

## English

### In short
- You can play without an account. The game has no ads, analytics or tracking, and we do not sell data.
- An account is for friends, chat with them and keeping achievements. You can delete it in the game.
- When you play online, whoever runs the server sees your IP address. Often that is another player, not us.

### Who is responsible
[Name or studio], [country], data questions: [address].
[EU representative, if the lawyer says one is needed.]

### Without an account
Single player and bot matches send nothing about you. The network is used only here:

| When | Who sees your IP address |
|---|---|
| Starting the game on Windows: update check | GitHub |
| The game's web site: the page and downloads | GitHub |
| Multiplayer screen: public server list | Supabase, which runs our list |
| Playing on someone's server | whoever runs that server |

### With an account

| Data | Why | How long |
|---|---|---|
| Email | sign-in, confirmation code, password reset | as long as the account exists |
| Nick | so friends can find you and see you in game | as long as the account exists |
| Password | sign-in; only a salted scrypt hash, we never know the password | as long as the account exists |
| Session token | so you do not type the password every time; only its hash | until you sign out, change the password or delete the account |
| Hours played, achievements, soldier look | your profile | as long as the account exists |
| Last active time | shows friends that you are playing | as long as the account exists |
| Friends and friend requests | the friends feature | until you remove the friend or the account |
| Messages to friends | chat | until either of the two deletes their account |
| Internal game key (servers only get one derived from it, different for each) | rejoining a match after a dropped connection | as long as the account exists |
| Email a code was requested for | confirming the address | the code works for 15 minutes; the record stays until the code is used or replaced, or the account is deleted |
| Email, IP address or account number, and time of a try | protection against password guessing and spam | an hour, then erased the next time anyone uses the service |

Legal grounds: performing our agreement with you (account, friends, chat), our legitimate interest in security (attempt
counters), your consent (crash report). [The lawyer confirms.]

We do **not** collect payment data, phone number, contacts or precise location. The answers to the questions before
registering are neither stored nor sent anywhere.

### Who sees what
- **Other players:** your nick, your soldiers' look and what you write in match chat. Anyone who knows your nick can send a friend request.
- **Friends:** also whether you are playing and your hours. No player sees your email.
- **Whoever runs the server you play on:** your IP address, nick, match chat and a code for rejoining, valid on their server only. Nicks are written to a log on
  their computer. These are independent people; we do not control what they do with it.
- **Us:** messages to friends are not end-to-end encrypted, so technically we have access to them. We read them only to look
  into a complaint or when the law requires it.

- **Voice chat (castle siege):** the people of your group hear your voice. It passes through the computer of whoever runs the server; the
  game records it nowhere, but technically that person could listen. The microphone is on only while there are other people in your group or
  you test it in the settings; sound is sent while you hold V (or while you speak, if you chose "Always"). The chat can be turned off.

The account connection uses HTTPS. The connection to a game server during a match is **not encrypted**: do not write or say
passwords or other personal things in match chat.

### If you host a server
- Those who connect see your IP address.
- The game asks your router to open a port (UPnP) while the server runs, so friends can join.
- If you turn on "show in the list", the name, **IP address and port**, player count, version and whether a match is on become
  visible to everyone. The entry leaves the list about 75 seconds after the server stops.

### Crash report
After a crash the game asks once whether to send a report. Nothing is sent without your yes. It holds the error text, game
version, operating system and video card. The path of your user folder is replaced with "~". No account or email is attached.
We keep the last 500 reports.

### What stays on your computer
Settings, nick, email, session token and the last server address in `settings.cfg`, plus the game's logs. Do not send
`settings.cfg` to anyone: the token opens your account. Signing out erases the email and the token.

### Who we share data with
- **Supabase**: database and server functions, region [Supabase project region]. Keeps technical logs with IP addresses [period by plan].
- **[Mail service]**: sends the code mails, sees the address and the text.
- Public authorities: only when the law requires it.

[If data leaves the EU or Ukraine: on what basis.]

### How to delete the account
In game: menu → your nick → "Delete account" → password. The account, its sessions, friends and all messages both ways are
erased at once. If you cannot sign in, mail [address] from the account's email. Backups may keep the data for up to [period by Supabase plan].

### Age
Accounts are for ages [13] and up. [Where the law asks for more, up to 16, a parent's consent is needed.] If we learn that a
younger child made an account, we delete it. Parents can mail [address].

### Your rights
You can ask what data we hold, get a copy, correct it, delete it, restrict its use or object to it. Mail [address]; we answer
within a month. You can also complain: in Ukraine to the Parliament Commissioner for Human Rights, in the EU to your data
protection authority.

### If there is a leak
If a leak puts you at risk, we will write to the account's email: what happened, which data it touched and what to do.

### Changes
We announce important changes in the game before they take effect. Earlier versions are in this file's history.
