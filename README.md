# 🎵 FourteenPlayer

<div align="center">

<img src="https://github.com/muzdilapills/FourteenPlayer/blob/main/app_icon.png?raw=true" width="128" alt="FourteenPlayer Logo" />

### Тактильный и лёгкий музыкальный плеер для Windows и Android
**Фирменный стиль Dark Emerald («тёмный титан и полированный изумруд»), минимальная нагрузка и глубокая интеграция с системой**

[![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011%20(v2.4.2)-0078D6?style=for-the-badge&logo=windows)](https://github.com/muzdilapills/FourteenPlayer/releases)
[![Android](https://img.shields.io/badge/Android-10%2B%20(v2.0)-3DDC84?style=for-the-badge&logo=android)](https://github.com/muzdilapills/FourteenPlayer/releases)
[![Theme](https://img.shields.io/badge/Theme-Dark%20Emerald%20Tactile-10B981?style=for-the-badge)](https://github.com/muzdilapills/FourteenPlayer)
[![Releases](https://img.shields.io/badge/Releases-GitHub-brightgreen?style=for-the-badge&logo=github)](https://github.com/muzdilapills/FourteenPlayer/releases)

</div>

---

## 📖 О проекте

**FourteenPlayer** — это кроссплатформенный локальный (и с поддержкой SoundCloud на ПК) музыкальный проигрыватель в едином тёмно-изумрудном тактильном дизайне (`#0C0E14` / `#10B981`). Проект состоит из двух версий:

- **FourteenPlayer for Windows (`v2.4.2`)** — десктопный плеер на C# / WPF (.NET 9).
- **FourteenPlayer for Android (`v2.0`, тег `a2.0`)** — мобильный плеер на нативной Java (Android 10+).

---

## 💻 FourteenPlayer for Windows (`v2.4.2`)

### ✨ Основные возможности
- **Нативная интеграция с Windows SMTC**: отображение текущего трека, исполнителя, альбома и обложки в системном оверлее громкости Windows, управление медиаклавишами клавиатуры и гарнитур.
- **Discord Rich Presence**: трансляция текущего трека («Слушает FourteenPlayer»), статуса паузы и кастомного Application ID / картинки активности.
- **Поиск и скачивание из SoundCloud**: отдельное окно поиска по трекам, альбомам и плейлистам, просмотр содержимого альбомов и скачивание в папку `SCmusic` рядом с плеером с автодобавлением в библиотеку («Добавленное») при запуске.
- **Очередь воспроизведения (`Q`)**: просмотр предстоящих треков в обычном и перемешанном порядке, единая очередь Shuffle без повторений.
- **Переименование файлов на диске (`F2`)**: переименование аудиофайла прямо из плеера с защитой расширения (даже во время воспроизведения).
- **Плейлисты и медиатека**: вкладки плейлистов, быстрый поиск, Drag & Drop файлов и папок, чтение ID3-тегов (`MP3`, `WAV`, `FLAC`, `M4A`, `AAC`, `WMA`, `OGG`).
- **Работа в системном трее и низкая нагрузка**: сворачивание в трей, монитор ОЗУ/ЦП в реальном времени.
- **Умное обновление и история версий**: проверка обновлений только среди Windows-релизов (`.exe`), встроенное окно истории версий по клику на бейдж `v2.4.2`, автономный установщик `Setup.exe`.

### 🛠 Стек (Windows)
- **Язык и рантайм**: C# / `.NET 9.0` (`net9.0-windows10.0.19041.0`)
- **UI**: Windows Presentation Foundation (WPF) + WinForms (для инсталлятора)
- **Интеграция**: WinRT `SystemMediaTransportControls` (SMTC), Discord Rich Presence
- **Библиотеки**: `SoundCloudExplode` (`1.6.7`)

### ⌨ Горячие клавиши (Windows)
| Клавиша / Жест | Действие |
| :--- | :--- |
| **Пробел** | Воспроизведение / Пауза |
| **← / →** | Перемотка назад / вперёд на 5 секунд |
| **Ctrl + ← / →** | Предыдущий / Следующий трек |
| **↑ / ↓** | Громкость ±5% |
| **Колесо мыши** | Плавная регулировка громкости |
| **Q** | Открыть окно очереди воспроизведения |
| **F2** | Переименовать выбранный файл на диске |
| **M** | Выключить / включить звук (Mute) |
| **S** | Переключить случайный порядок (Shuffle) |
| **R** | Переключить режим повтора |
| **Delete** | Удалить трек из списка |
| **Esc** | Закрыть открытое окно или модалку |

---

## 📱 FourteenPlayer for Android (`v2.0`)

### ✨ Основные возможности
- **Увеличенный Dark Emerald интерфейс и векторные иконки**: крупная карточка Now Playing, чёткие векторные иконки вместо системных эмодзи, настраиваемая обложка (из галереи или стандартный стиль) и никнейм пользователя в шапке.
- **Синхронизация с громкостью телефона**: ползунок громкости и кнопка звука в плеере напрямую управляют системной громкостью мультимедиа (`STREAM_MUSIC`) и мгновенно обновляются при нажатии физических кнопок громкости на смартфоне.
- **Интеграция в систему Android**: управление воспроизведением в шторке уведомлений и на экране блокировки (`MediaSessionCompat` + `NotificationCompat.MediaStyle`), режим **Picture-in-Picture (PiP)** и виджет для рабочего стола.
- **Медиатека и умные плейлисты**: добавление отдельных аудиофайлов и целых папок через SAF (`DocumentFile`), автоматическое сканирование музыки телефона (`MediaStore`), мгновенный поиск, переименование и удаление треков.
- **Кнопка «Плейлисты» при переполнении**: когда вкладки плейлистов перестают помещаться в строку, появляется кнопка «Плейлисты», открывающая экран со всеми плейлистами для просмотра, переключения, удаления и создания новых.
- **История версий и проверка `.apk`-обновлений**: клик по бейджу `v2.0` открывает страницу истории Android-версий; автопроверка обновлений на GitHub учитывает только релизы с `.apk`-файлами (теги формата `a2.0`) и игнорирует Windows-релизы.

### 🛠 Стек (Android)
- **Язык и платформа**: Java (Java 17), нативный Android SDK (`minSdk 29` / Android 10+, `compileSdk 34` / `targetSdk 34`)
- **Сборка**: Gradle 8.5 + Android Gradle Plugin 8.2.2
- **UI**: XML, `VectorDrawable`, `AndroidX AppCompat` (`1.6.1`), `Material Components` (`1.11.0`), `ConstraintLayout`, `RecyclerView` (`1.3.2`)
- **Аудио и система**: `MediaPlayer`, `AudioManager` (`STREAM_MUSIC`), `Foreground Service` (`mediaPlayback`), `MediaSessionCompat` / `androidx.media` (`1.7.0`), `AppWidgetProvider`
- **Файлы и сеть**: `MediaMetadataRetriever`, `MediaStore`, `androidx.documentfile`, `SharedPreferences` + `org.json`, `HttpURLConnection` (GitHub Releases API)

---

## 📥 Установка

### Windows
1. Перейдите в [Релизы на GitHub](https://github.com/muzdilapills/FourteenPlayer/releases).
2. Скачайте **`FourteenPlayer_v2.4.2_Setup.exe`** и запустите установщик.

### Android
1. Перейдите в [Релизы на GitHub](https://github.com/muzdilapills/FourteenPlayer/releases) (тег **`a2.0`**).
2. Скачайте **`FourteenPlayer_v2.0.apk`**, установите на Android 10+ и выдайте разрешение на доступ к аудиофайлам.

---

## 🛠 Сборка из исходников

### Windows
```bash
dotnet build FourteenPlayer.csproj -c Release
```

### Android
```bash
cd FourteenPlayer_Android
./gradlew assembleDebug
```
Собранный `.apk` появится в `app/build/outputs/apk/debug/app-debug.apk`.

---

## 🌐 Ссылки

- **Релизы (Windows & Android)**: [github.com/muzdilapills/FourteenPlayer/releases](https://github.com/muzdilapills/FourteenPlayer/releases)
- **Автор**: [muzdilapills](https://github.com/muzdilapills)
- **Telegram-канал**: [@muzdilapills](https://t.me/muzdilapills)
