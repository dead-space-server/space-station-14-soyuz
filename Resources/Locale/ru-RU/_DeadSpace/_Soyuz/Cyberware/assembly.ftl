soyuz-research-technology-cyberware = производство имплантов
soyuz-assembly-title = Монтажный стол
soyuz-assembly-implant = { $name } | заготовок: { $blanks } | усилителей для ГОСТа: { $target }
soyuz-assembly-insert-blueprint = Вставьте чертёж в стол.
soyuz-assembly-status-none = Ядро не запитано.
soyuz-assembly-status = Рабочие усилители: { $working } из { $target }
soyuz-assembly-power = Энергия: { $used }/{ $max }
soyuz-assembly-overload = Перегрузка: чипам не хватает энергии.
soyuz-assembly-module-gentle = щадящий
soyuz-assembly-module-overclock = разгон
soyuz-assembly-module-safety = страховка
soyuz-assembly-solder = Спаять
soyuz-assembly-repeat = По схеме
soyuz-assembly-rotate = Повернуть
soyuz-assembly-clear = Очистить
soyuz-assembly-eject-blueprint = Вынуть чертёж
soyuz-assembly-eject-parts = Выгрузить детали
soyuz-assembly-quality-crude = Кустарный
soyuz-assembly-quality-factory = Заводской
soyuz-assembly-quality-gost = ГОСТ
soyuz-assembly-quality-mark = Знак качества
soyuz-assembly-blueprint-busy = В столе уже есть чертёж.
soyuz-assembly-part-loaded = Загружено: { $name }.
soyuz-assembly-no-core = Ядро не запитано.
soyuz-assembly-no-parts = Не хватает чипов или заготовки.
soyuz-assembly-done = Имплант собран: { $quality }.
soyuz-assembly-effect-strength = Качество сборки: { $percent }% силы.
soyuz-assembly-card = в запасе: { $count } | энергия: { $power }
soyuz-assembly-info-strength = Сила эффектов: { $percent }%
soyuz-assembly-info-cost = Цена человечности: { $cost }
soyuz-assembly-help-text =
    [bold][color=#f2c240]Как паять[/color][/bold]
    1. Вставьте чертёж в стол. Загрузите чипы и заготовку, кликая ими по столу.
    2. Выберите чип слева. ЛКМ по плате ставит его, ЛКМ по чипу снимает, ПКМ поворачивает.
    3. Проведите питание от жёлтого разъёма дорожками. Их выводы должны смотреть друг на друга.
    4. Запитайте ядро. Без него паять нельзя.
    5. Следите за энергией: всё сразу не поместится.
    { "" }
    [bold][color=#4dd161]Усилители и качество[/color][/bold]
    Усилителю нужны питание и радиатор рядом. Он не должен касаться ядра и других усилителей.
    Красная метка: перегрев. Розовая: помехи.
    Золотая клетка удваивает усилитель, горячая требует два радиатора.
    Для «Знака качества» нужен эталонный усилитель и плата без перегрева и помех.
    { "" }
    [bold][color=#c74545]Модули[/color][/bold]
    Щадящий снижает цену человечности. Разгон усиливает эффекты, но поднимает цену. Страховка не даёт хрупкому импланту сломаться при извлечении.
    { "" }
    Окно можно закрыть: плата сохранится на чертеже.
