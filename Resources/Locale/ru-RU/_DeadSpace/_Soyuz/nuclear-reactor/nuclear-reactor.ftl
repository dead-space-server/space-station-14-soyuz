ent-SoyuzNuclearReactor = ядерный реактор
    .desc = Паровой ядерный реактор. Нагревает пар за счёт стержней. Вход пара, вход добавок и выход горячего пара расположены снизу слева направо.
ent-SoyuzReactorRodUranium = урановый стержень
    .desc = Топливный стержень реактора. Средняя мощность, стабилен. После выработки становится радиоактивным.
ent-SoyuzReactorRodPlutonium = плутониевый стержень
    .desc = Топливный стержень реактора. Максимальная мощность, но очень нестабилен и быстро вырабатывается.
ent-SoyuzReactorRodModerator = стержень-замедлитель
    .desc = Не греется сам, но гасит нагрев и повышает стабильность реактора. Не вырабатывается.
ent-SoyuzSteamGenerator = парогенератор
    .desc = Превращает воду из ближайшего бака в пар. Вывод пара расположен снизу справа. Требует питания.
ent-SoyuzSteamTurbine = паровая турбина
    .desc = Забирает энергию у горячего пара и отдаёт её в высоковольтную сеть. Вход пара слева, ВВ-кабель по центру, выход пара справа.
ent-SoyuzSteamCondenser = конденсатор пара
    .desc = Превращает отработанный пар обратно в воду и возвращает её в ближайший бак. Вход пара слева снизу. Требует питания.
ent-SoyuzReactorWaterTank = бак питательной воды
    .desc = Запас воды для парогенератора и конденсатора. Ставьте рядом с ними, в пределах нескольких тайлов.
ent-SoyuzReactorPortPipe = порт трубы
    .desc = Невидимый соединительный порт большой машины.
ent-SoyuzReactorPortPower = порт питания
    .desc = Невидимый соединительный порт большой машины.

reactor-announce-sender = Система контроля реактора
reactor-announce-warning = Внимание! { $name }: опасные параметры. Проверьте температуру, давление и стабильность.
reactor-announce-critical = ТРЕВОГА! { $name } в критическом состоянии. Возможен взрыв. Немедленно покиньте зону!
reactor-announce-scram = { $name }: сработала аварийная защита, стержни извлечены.
generator-announce-warning = Внимание! { $name }: опасное давление или нехватка воды.
turbine-announce-warning = Внимание! { $name }: сильный износ турбины. Проверьте температуру и давление пара.

reactor-eject-denied = Сначала остановите реактор и дождитесь, пока он остынет.

reactor-state-off = Остановлен
reactor-state-active = Работает
reactor-state-warning = Опасность
reactor-state-critical = КРИТИЧЕСКИЙ

reactor-line-state = Состояние
reactor-line-body-temp = Корпус
reactor-line-steam-temp = Пар
reactor-line-pressure = Давление
reactor-line-power = Тепловая мощность
reactor-line-instability = Нестабильность
reactor-line-insertion = Погружение стержней
reactor-line-countdown = До взрыва
reactor-line-steam-moles = Пар в камере

reactor-ctl-insertion = Погружение стержней
reactor-ctl-auto = Автоматика (следовать нагрузке)
reactor-ctl-auto-temp = Целевая температура пара
reactor-ctl-steam-limit = Давление на входе пара
reactor-ctl-additive-limit = Давление на входе добавок
reactor-ctl-scram = АВАРИЙНАЯ ОСТАНОВКА
reactor-ctl-reset-scram = Сбросить аварийную остановку
reactor-ctl-eject = Извлечь стержень { $slot }

reactor-slot-name = Слот стержня
reactor-slot-empty = { $slot }: пусто
reactor-slot-rod = { $slot }: { $name } ({ $fuel }%)
reactor-slot-spent = { $slot }: { $name } (отработан)

generator-line-tank = Вода в баке
generator-no-tank = бак не найден
generator-line-production = Выработка пара
generator-line-dry = Сухой ход, до аварии
generator-ctl-enabled = Парогенератор
generator-ctl-rate = Производительность
generator-ctl-valve = Предохранительный клапан

turbine-line-power = Выработка
turbine-line-flow = Расход пара
turbine-line-inlet = Температура на входе
turbine-line-damage = Износ
turbine-ctl-enabled = Турбина
turbine-ctl-flow = Лимит расхода пара

condenser-line-rate = Конденсация

reactor-gas-frezon = Фрезон
reactor-gas-nitrogen = Азот
reactor-gas-carbon-dioxide = Углекислый газ
reactor-gas-ammonia = Аммиак
reactor-gas-noblium = Ноблиум
reactor-gas-oxygen = Кислород
reactor-gas-nitrous-oxide = Закись азота
reactor-gas-plasma = Плазма
reactor-gas-tritium = Тритий
