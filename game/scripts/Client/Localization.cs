using System.Collections.Generic;
using Godot;

namespace NightArtillery.Client;

/// <summary>UI strings. Ukrainian is the primary language, English the second one.</summary>
public static class Localization
{
    private static readonly Dictionary<string, (string uk, string en)> Strings = new()
    {
        ["hud.hp"] = ("Міцність", "Integrity"),
        ["hud.coins"] = ("Монети", "Coins"),
        ["hud.wind"] = ("Вітер", "Wind"),
        ["hud.wind_change"] = ("зміна через {0} с", "changes in {0} s"),
        ["hud.reload"] = ("Перезарядка", "Reloading"),
        ["hud.ready"] = ("Готово до пострілу", "Ready to fire"),
        ["hud.azimuth"] = ("Азимут", "Azimuth"),
        ["hud.distance"] = ("Дальність", "Distance"),
        ["hud.incoming"] = ("ВХІДНИЙ СНАРЯД", "INCOMING SHELL"),
        ["hud.destroyed"] = ("БАЗУ ЗНИЩЕНО", "BASE DESTROYED"),
        ["hud.respawn"] = ("Нова позиція через {0} с", "Relocating in {0} s"),
        ["hud.match_over"] = ("МАТЧ ЗАВЕРШЕНО", "MATCH OVER"),
        ["hud.winner"] = ("Переможець: {0}", "Winner: {0}"),
        ["hud.hint"] = ("A/D — азимут · W/S — дальність · ПКМ+миша — наведення · Пробіл/ЛКМ — вогонь · M — карта · B — магазин · G — обслуга стоп/вогонь · C — камера снаряда · Tab — гравці",
                        "A/D azimuth · W/S distance · RMB+mouse aim · Space/LMB fire · M map · B shop · G crew hold/fire · C shell camera · Tab players"),
        ["hud.killfeed"] = ("{0} знищив {1}", "{0} destroyed {1}"),
        ["hud.hit"] = ("Влучання! −{0} міцності", "Hit! −{0} integrity"),
        ["unit.s_value"] = ("{0} с", "{0} s"),
        ["unit.m_value"] = ("{0} м", "{0} m"),
        ["unit.accel_value"] = ("{0} м/с²", "{0} m/s²"),
        ["hud.revealed"] = ("Розкрито базу: {0}", "Base revealed: {0}"),
        ["score.title"] = ("Гравці", "Players"),
        ["score.name"] = ("Гравець", "Player"),
        ["score.kills"] = ("Знищ.", "Kills"),
        ["score.deaths"] = ("Втрат", "Deaths"),
        ["score.damage"] = ("Шкода", "Damage"),
        ["score.weapon"] = ("Зброя", "Weapon"),
        ["map.title"] = ("ТАКТИЧНА КАРТА", "TACTICAL MAP"),
        ["map.hint"] = ("ЛКМ — навести · колесо — зум · ПКМ — зсув · M — закрити", "LMB aim · wheel zoom · RMB pan · M close"),
        ["map.you"] = ("Ви", "You"),
        ["shop.title"] = ("АРСЕНАЛ", "ARSENAL"),
        ["shop.weapons"] = ("Зброя", "Weapons"),
        ["shop.upgrades"] = ("Покращення", "Upgrades"),
        ["shop.buy"] = ("Купити {0}", "Buy {0}"),
        ["shop.equip"] = ("Обрати", "Equip"),
        ["shop.equipped"] = ("Обрано", "Equipped"),
        ["shop.max"] = ("Макс.", "Max"),
        ["shop.stats"] = ("Дальн. {0} м · радіус {1} м · шкода {2} · {3} с · розкид {4}°", "Range {0} m · radius {1} m · dmg {2} · {3} s · spread {4}°"),
        ["weapon.mortar82"] = ("Міномет 82 мм", "82 mm mortar"),
        ["weapon.mortar120"] = ("Важкий міномет 120 мм", "120 mm heavy mortar"),
        ["weapon.howitzer152"] = ("Гаубиця 152 мм", "152 mm howitzer"),
        ["weapon.rockets"] = ("Реактивна установка", "Rocket launcher"),
        ["shop.crew"] = ("Обслуга", "Crew"),
        ["shop.crew_desc"] = ("Сама стріляє за вашою останньою наводкою, якщо ви не вистрілили за {0} с після перезарядки",
                              "Fires your last aim on its own if you don't shoot within {0} s of reloading"),
        ["shop.crew_next"] = ("Найняти бійця", "Hire a gunner"),
        ["shop.crew_full"] = ("Повний розрахунок", "Full crew"),
        ["crew.hold"] = ("Обслуга ({0}): тримає вогонь · G", "Crew ({0}): holding fire · G"),
        ["crew.no_order"] = ("Обслуга ({0}): чекає на ваш постріл", "Crew ({0}): waiting for your first shot"),
        ["crew.loading"] = ("Обслуга ({0}): заряджає", "Crew ({0}): loading"),
        ["crew.firing_in"] = ("Обслуга ({0}): вогонь через {1} с", "Crew ({0}): firing in {1} s"),
        ["crew.out_of_range"] = ("Обслуга ({0}): ціль поза дальністю", "Crew ({0}): target out of range"),
        ["work.fort_level"] = ("Укріплення: рівень {0}/{1}", "Fortification: level {0}/{1}"),
        ["work.sheltering"] = ("Будівельники ({0}): в укритті", "Builders ({0}): taking cover"),
        ["work.building"] = ("Будівельники ({0}): зводять рівень {1} — {2}%", "Builders ({0}): building level {1} — {2}%"),
        ["work.repairing"] = ("Будівельники ({0}): ремонт +{1}/с", "Builders ({0}): repairing +{1}/s"),
        ["work.idle"] = ("Будівельники ({0}): чекають роботи", "Builders ({0}): standing by"),
        ["shop.builders"] = ("Будівельники", "Builders"),
        ["shop.builders_next"] = ("Найняти будівельника", "Hire a builder"),
        ["shop.builders_full"] = ("Повна бригада", "Full team"),
        ["shop.builders_desc"] = ("Ремонт {0} міцності/с, коли база {1} с без влучань; без них укріплення не збудувати",
                                  "Repair {0} integrity/s once the base is {1} s without hits; needed for fortifications"),
        ["shop.fort"] = ("Укріплення бази", "Base fortification"),
        ["shop.fort_1"] = ("Контрфорси, броньовані ворота, галереї на стінах", "Buttresses, armoured gate, wall hoardings"),
        ["shop.fort_2"] = ("Габіони навколо замку", "Gabion ring around the castle"),
        ["shop.fort_3"] = ("Бетонні бастіони й протитанкові їжаки", "Concrete bastions and hedgehogs"),
        ["shop.fort_desc"] = ("Міцність {0} → {1} · робота {2} с для бригади з {3}", "Integrity {0} → {1} · {2} s of work for {3} builder(s)"),
        ["shop.fort_build"] = ("Будувати {0}", "Build {0}"),
        ["shop.fort_need_builders"] = ("Потрібні будівельники", "Needs builders"),
        ["shop.fort_busy"] = ("Будується {0}%", "Building {0}%"),
        ["shop.fort_lost"] = ("При знищенні бази втрачається 1 рівень", "A destroyed base loses 1 level"),
        ["upgrade.0"] = ("Точність (−18% розкиду)", "Accuracy (−18% spread)"),
        ["upgrade.1"] = ("Перезарядка (−15%)", "Reload (−15%)"),
        ["upgrade.2"] = ("Потужність (+20% шкоди)", "Power (+20% damage)"),
        ["upgrade.3"] = ("Радіус (+15%)", "Blast radius (+15%)"),

        ["menu.title"] = ("НІЧНА АРТИЛЕРІЯ", "NIGHT ARTILLERY"),
        ["menu.subtitle"] = ("Пристрілюйся. Влучай. Тримай замок.", "Range in. Hit hard. Hold the castle."),
        ["menu.new_game"] = ("Нова гра", "New game"),
        ["menu.multiplayer"] = ("Мережева гра", "Multiplayer"),
        ["menu.soon"] = ("скоро", "soon"),
        ["menu.settings"] = ("Налаштування", "Settings"),
        ["menu.quit"] = ("Вихід", "Quit"),
        ["menu.back"] = ("Назад", "Back"),
        ["menu.start"] = ("В бій", "Deploy"),
        ["menu.name"] = ("Позивний", "Call sign"),
        ["menu.bots"] = ("Суперники (боти)", "Opponents (bots)"),
        ["menu.map"] = ("Карта", "Map"),
        ["menu.random_map"] = ("Випадкова", "Random"),
        ["menu.seed"] = ("Зерно карти", "Map seed"),
        ["menu.rules"] = ("Перемога: {0} знищень або найбільше за {1} хв", "Win: {0} kills, or the most after {1} min"),
        ["menu.version"] = ("Одиночна гра з ботами · мережа в розробці", "Single player vs bots · networking in progress"),

        ["settings.title"] = ("НАЛАШТУВАННЯ", "SETTINGS"),
        ["settings.language"] = ("Мова", "Language"),
        ["settings.fullscreen"] = ("На весь екран", "Fullscreen"),
        ["settings.resolution"] = ("Розмір вікна", "Window size"),
        ["settings.trees"] = ("Густота лісу", "Forest density"),
        ["settings.fog"] = ("Об'ємний туман", "Volumetric fog"),
        ["settings.mouse"] = ("Чутливість миші", "Mouse sensitivity"),
        ["settings.vol_master"] = ("Гучність: загальна", "Volume: master"),
        ["settings.vol_sfx"] = ("Гучність: бій", "Volume: battle"),
        ["settings.vol_ui"] = ("Гучність: інтерфейс", "Volume: interface"),
        ["settings.vol_ambient"] = ("Гучність: ніч і вітер", "Volume: night & wind"),
        ["settings.next_match"] = ("Ліс змінюється з наступного матчу", "Forest changes from the next match"),

        ["pause.title"] = ("ПАУЗА", "PAUSED"),
        ["pause.resume"] = ("Продовжити", "Resume"),
        ["pause.to_menu"] = ("Вийти в меню", "Exit to menu"),
        ["pause.quit"] = ("Вийти з гри", "Quit game"),

        ["end.victory"] = ("ПЕРЕМОГА", "VICTORY"),
        ["end.defeat"] = ("ПОРАЗКА", "DEFEAT"),
        ["end.winner"] = ("Переміг {0}: {1} знищень, {2} шкоди", "{0} wins: {1} kills, {2} damage"),
        ["end.duration"] = ("Матч тривав {0}", "Match length {0}"),
        ["end.again"] = ("Ще раз", "Play again"),
        ["end.menu"] = ("В меню", "Main menu"),
    };

    private static bool _installed;

    public static void Install(string locale = "uk")
    {
        if (_installed) { TranslationServer.SetLocale(locale); return; }
        _installed = true;
        var uk = new Translation { Locale = "uk" };
        var en = new Translation { Locale = "en" };
        foreach (var (key, (u, e)) in Strings)
        {
            uk.AddMessage(key, u);
            en.AddMessage(key, e);
        }
        TranslationServer.AddTranslation(uk);
        TranslationServer.AddTranslation(en);
        TranslationServer.SetLocale(locale);
    }

    public static string T(string key) => TranslationServer.Translate(key);
    public static string T(string key, params object[] args) => string.Format(TranslationServer.Translate(key), args);
}
