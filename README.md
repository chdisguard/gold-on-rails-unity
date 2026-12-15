# Золото на рельсах — Unity

Нативный порт браузерной игры на Unity 6000.5.9f1. Геометрия станции экспортирована из проекта Three.js и загружается как Unity Mesh. Правила и экономика реализованы на C#. Порт использует те же портреты и звуки.

## Windows

Распакуй архив из Releases целиком. Запусти GoldOnRails.exe рядом с папкой GoldOnRails_Data.

## Проект

Открой папку в Unity 6000.5.9f1. Сцена находится в Assets/Scenes/GoldOnRails.unity. Меню Gold on Rails → Build Windows x64 собирает игру в Build/Windows.

Если локальный Package Manager не запускается, эту сборку можно запустить из командной строки Unity с параметрами -batchmode -nographics -noUpm -quit -buildTarget Win64 -executeMethod BuildWindows.Build.

Мышь с зажатой правой кнопкой и WASD поворачивают камеру. E или щелчок взаимодействуют с объектом. Стрелка возвращает взгляд от стола. Esc открывает меню, M переключает звук.

Rules.cs — игровая модель. RailsGame.cs — построение сцены и управление. Resources/Room.json содержит геометрию, Resources/Rules.json — конфигурацию уровней и предметов. [Исходная браузерная версия](https://github.com/chdisguard/gold-on-rails).
