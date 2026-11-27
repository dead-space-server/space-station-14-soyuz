# Состояния шкалы
redspace-state-stable = Стабильно
redspace-state-stable-desc = Фоновый уровень Редспейса в норме. Аномалий не зафиксировано.
redspace-state-unstable = Нестабильно
redspace-state-unstable-desc = Зафиксированы слабые колебания Редспейса. Возможны мелкие аномалии.
redspace-state-critical = Критично
redspace-state-critical-desc = Редспейс сильно нестабилен. Возможны проявления способностей у экипажа и сбои оборудования.
redspace-state-breach = Прорыв
redspace-state-breach-desc = Граница реальности нарушена. Угроза для станции и экипажа.

# Маркеры на графике
redspace-marker-state-changed = Смена состояния: { $detail }

# Тренд
redspace-trend-stable = Стабильно
redspace-trend-rising = Растёт
redspace-trend-falling = Падает
redspace-trend-rate = { $rate } %/мин

# PDA: монитор Редспейса
redspace-monitor-program-name = Монитор Редспейса
redspace-monitor-level = Уровень: { $level }
redspace-monitor-no-access = Доступ запрещён. Требуется допуск научного отдела.
redspace-monitor-no-signal = Нет данных. Датчики Редспейса не отвечают.
redspace-monitor-trend = { $arrow } { $trend } ({ $rate } %/мин)
redspace-monitor-chart-start = -{ $minutes } мин
redspace-monitor-chart-now = сейчас
redspace-monitor-ago-seconds = { $seconds } с назад
redspace-monitor-ago-minutes = { $minutes } мин { $seconds } с назад
redspace-monitor-tooltip-line = { $ago }: { $text }
