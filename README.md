**🌐 Language:** [🇬🇧 English](#-english) | [🇷🇺 Русский](#-русский)

## 🇬🇧 English

# 🎞️ v1ab – Smart AV1 Video Compressor

![Platform](https://shields.io/badge/Windows-10%2F11-blue?logo=windows) ![Codec](https://shields.io/badge/Codec-AV1-brightgreen) ![License](https://shields.io/badge/License-MIT-yellow.svg)

**v1ab** is a smart C# console shell on top of `ab-av1` and `FFmpeg`, designed to automatically compress video into the modern **AV1** codec without manually selecting settings and losing visual quality.

---

## ✨ Features implemented and how they work

### 1. 🧠 Smart engine selection (GPU vs CPU)
The program does not force the user to understand the console flags of encoders. Before starting work, it analyzes the resolution (FullHD, 2K, 4K) and duration of each file, predicts the processing time and selects the optimal tool:
* **NVIDIA NVENC AV1 (`av1_nvenc`)** - used for long videos and high resolution (2K/4K). Compresses video several times faster using a video card (RTX 4000+).
* **SVT-AV1 (`libsvtav1`)** is a software codec on the processor. Gives the maximum compression ratio (15–25% less file weight), ideal for short videos or systems without AV1 hardware.
* **Three operating modes to choose from:**
  * `Auto` - the program itself decides what is more profitable for each file in the queue.
  * `Speed` - forcefully sends all files to the video card.
  * `Quality` - forcibly compresses everything on the processor for the sake of the minimum size.

### 2. 🎯 Automatic selection of quality based on the VMAF metric
Instead of static presets (which blur the picture on some videos and create giant files on others), the utility uses the **VMAF** perceptual metric from Netflix:
* Control samples are cut from the video, on which the algorithm uses the binary search method to find the ideal compression factor (`CRF`).
* Target threshold is set to **VMAF 94–95** - the image remains visually indistinguishable from the original while reducing the file weight by **70–80%**.

### 3. 🔊 Smart compatibility of audio tracks (`.mkv` and `.mp4`)
* By default, the audio track is copied without compression (`-c:a copy`), maintaining 100% of the original quality.
* If the user has selected the **`.mp4`** container, the program checks the audio codec in advance: compatible formats (`AAC`, `MP3`, `AC3`, `EAC3`, `Opus`) are copied directly, and incompatible ones (`PCM`, `FLAC`, `Vorbis`) are automatically recoded to `AAC`.
* If a track contains technical data (`tmcd`) it will not be allowed to be copied to avoid encoding errors

### 4. 📂 Batch processing, Drag-and-Drop & Context Menu
* Supports dragging and dropping a single file, a group of files, or an entire folder (including all nested subfolders) directly onto the `v1ab.exe` icon.
* **Windows Explorer Context Menu:** Optional one-time setup adds a **"Compress with v1ab"** action directly to the Windows right-click menu for video files, folders, and folder backgrounds (`HKEY_CURRENT_USER`, no admin rights required). Automatically updates the executable path if you move the app folder.
* Automatically skips already compressed files (`*_compressed`), protecting the library from re-encoding.

### 5. 📊 Interactive TUI interface and analytics
* **Processing plan:** Before starting, displays a table with a list of all found files, their resolution, duration, audio codec, selected engine, and a **`TOTAL`** summary row with combined duration and total estimated processing time for batch queues.
* **Hybrid progress bar:** Combines a smooth time prediction timer with real data from the encoder logs, displaying the current stage (`Quality selection` -> `Encoding`).
* **Safe replacement of sources:** At the user's request, deletes the originals **only after** successful verification of the output file and renames the compressed video to the original name.
* **Final summary:** At the end of the work, it shows a table with the exact size of “Before”, “After” and the total amount of space saved.
* **Clean logging:** All technical output of `FFmpeg` and `ab-av1` is written to the `latest.log` file (overwritten on every run), without cluttering the terminal screen.
* **Windows Taskbar Progress:** Native Windows taskbar icon progress integration (shows VMAF analysis pulse, live encoding percentage, completion, skipped status, and error alerts directly on the app icon).

#### 6. 🎚️ Granular Quality Control (VMAF Presets & Per-File Override)
* **Three Target Quality Presets:** Choose between `High` (VMAF 95 — visually lossless / YouTube-ready), `Balanced` (VMAF 92 — best size-to-quality ratio for archives), and `Compact` (VMAF 88 — maximum disk space savings).
* **Per-File Quality Override:** After reviewing the initial processing plan table, you can interactively select specific files (via a multi-select checklist) and assign them a custom quality preset—the app automatically recalculates the optimal GPU/CPU engine for those files.

#### 7. 🔄 Built-in Auto-Updater & Real-Time ETA
* **One-Click Updates:** Checks GitHub Releases on startup and downloads updates with a live speed/size progress bar, seamlessly restarting the app while preserving dragged-and-dropped file arguments.
* **Live ETA Counter:** Displays estimated remaining time (`eta mm:ss`) alongside the progress bar for every file in the queue.
* **Smart Time Estimation & Self-Learning:** Displays estimated encoding time (`Est. Time`) in the processing plan based on video resolution, framerate (FPS), and your specific CPU/GPU model. Automatically calibrates speed coefficients locally and optionally syncs anonymous performance metrics with the community database.

#### 8. ⏰ Multi-Functional Post Processing Menu
* **Interactive Post-Encoding Menu:** After compression finishes, quickly jump to the output file in Windows Explorer, batch-compress more files without restarting, or exit safely (preventing accidental window closures from buffered keystrokes or waking from sleep).

---

## 🗺️ Roadmap
- [x] Automatic selection of CRF based on the VMAF metric
- [x] GPU/CPU load balancing
- [ ] Auto-detection of NVENC AV1 support on any PC
- [ ] Support for command line arguments (CLI flags)
- [x] Ability to adjust the level of compression quality (VMAF)
- [x] Automatic GitHub Releases update checker
- [ ] Command palette

---

## 🚀 How to use
1. **Launch via Windows Context Menu (fastest):**
   Right-click any video file, folder, or empty folder background in Windows Explorer and select **Compress with v1ab** *(available after enabling during first-time setup)*.
2. **Launch via Drag-and-Drop:**
   Drag the desired video files or video folder with the mouse directly onto `v1ab.exe`.
3. **Launch by double click:**
   Run `v1ab.exe` and paste the path to the file or folder into the console.
4. Use the arrow keys on your keyboard to select:
   * Compression mode (`Auto`, `Speed`, or `Quality`).
   * Target VMAF quality (`High`, `Balanced`, or `Compact`).
   * Output container (`.mkv` or `.mp4`).
   * Whether to delete source files after successful compression (`y/n`).
5. Review the plan table (and optionally override quality for specific files) to start encoding.

## 💾 Installation

* **Downloading the archive** Download the archive from the latest release and unpack it into a directory convenient for you (there should be a `.exe`, a `Tools` directory and a `.pdb` file inside)

---

## 🧪 Beta Testers
Thanks for your help in testing and finding bugs:
* [@arseniy-debug](https://github.com/arseniy-debug)
* [@fydg2901-maker](https://github.com/fydg2901-maker)

---

## 📄 License & Third-Party Software

* **v1ab** source code is licensed under the **MIT License**.
* Pre-built release archives bundle third-party CLI tools:
  * **ab-av1** by Alex Heretic — licensed under the [MIT License](https://github.com/alexheretic/ab-av1/blob/main/LICENSE).
  * **FFmpeg** (Full Build by gyan.dev) — licensed under the [GNU GPL v3](https://www.gnu.org/licenses/gpl-3.0.html). Source code for FFmpeg is available at [ffmpeg.org](https://ffmpeg.org/download.html).

## 🇷🇺 Русский
*(⬆️ [Back to English](#-english))*

# 🎞️ v1ab — Smart AV1 Video Compressor

![Platform](https://shields.io/badge/Windows-10%2F11-blue?logo=windows) ![Codec](https://shields.io/badge/Codec-AV1-brightgreen) ![License](https://shields.io/badge/License-MIT-yellow.svg)

**v1ab** — это умная консольная оболочка на C# поверх `ab-av1` и `FFmpeg`, созданная для автоматического сжатия видео в современный кодек **AV1** без ручного подбора настроек и потери визуального качества.

---

## ✨ Реализованные возможности и как они работают

### 1. 🧠 Умный выбор движка (GPU vs CPU)
Программа не заставляет пользователя разбираться в консольных флагах энкодеров. Перед началом работы она анализирует разрешение (FullHD, 2K, 4K) и длительность каждого файла, прогнозирует время обработки и выбирает оптимальный инструмент:
* **NVIDIA NVENC AV1 (`av1_nvenc`)** — используется для длинных роликов и высокого разрешения (2K/4K). Сжимает видео в несколько раз быстрее силами видеокарты (RTX 4000+).
* **SVT-AV1 (`libsvtav1`)** — программный кодек на процессоре. Даёт максимальную степень сжатия (на 15–25% меньший вес файла), идеально подходит для коротких роликов или систем без аппаратного AV1.
* **Три режима работы на выбор:**
  * `Auto` — программа сама решает, что выгоднее для каждого файла в очереди.
  * `Speed` — принудительно отправляет все файлы на видеокарту.
  * `Quality` — принудительно сжимает всё на процессоре ради минимального размера.

### 2. 🎯 Автоподбор качества по метрике VMAF
Вместо статичных пресетов (которые на одних видео «мылят» картинку, а на других создают гигантские файлы) утилита использует перцептивную метрику **VMAF** от Netflix:
* Из видео вырезаются контрольные сэмплы, на которых алгоритм методом бинарного поиска находит идеальный коэффициент сжатия (`CRF`).
* Целевой порог настроен на **VMAF 94–95** — картинка остаётся визуально неотличимой от оригинала при сокращении веса файла на **70–80%**.

### 3. 🔊 Умная совместимость аудиодорожек (`.mkv` и `.mp4`)
* По умолчанию звуковая дорожка копируется без пережатия (`-c:a copy`), сохраняя 100% исходного качества.
* Если пользователь выбрал контейнер **`.mp4`**, программа заранее проверяет кодек звука: совместимые форматы (`AAC`, `MP3`, `AC3`, `EAC3`, `Opus`) копируются напрямую, а несовместимые (`PCM`, `FLAC`, `Vorbis`) автоматически перекодируются в `AAC`.
* Если дорожка содержит технические данные (`tmcd`) то она не будет допущена к копированию во избежание ошибок кодирования

### 4. 📂 Пакетная обработка, Drag-and-Drop и контекстное меню
* Поддерживает перетаскивание одного файла, группы файлов или целой папки (включая все вложенные подпапки) прямо на иконку `v1ab.exe`.
* **Интеграция в контекстное меню Windows:** Одноразовая настройка при первом запуске позволяет добавить пункт **«Compress with v1ab»** в меню ПКМ Проводника для видеофайлов, папок и фона папки (`HKEY_CURRENT_USER`, без прав администратора). Автоматически обновляет путь в реестре при переносе папки с программой.
* Автоматически пропускает уже сжатые файлы (`*_compressed`), защищая библиотеку от повторного перекодирования.

### 5. 📊 Интерактивный TUI-интерфейс и аналитика
* **План обработки:** Перед стартом выводит таблицу со списком всех найденных файлов, их разрешением, длительностью, аудиокодеком, выбранным движком, а при пакетной обработке — строку **`TOTAL`** с общей длительностью и суммарным расчётным временем сжатия всей очереди.
* **Гибридный прогресс-бар:** Комбинирует плавный таймер прогноза времени с реальными данными из логов кодировщика, отображая текущий этап (`Quality selection` -> `Encoding`).
* **Безопасная замена исходников:** По желанию пользователя удаляет оригиналы **только после** успешной проверки выходного файла и переименовывает сжатое видео в исходное имя.
* **Итоговая сводка:** В конце работы показывает таблицу с точным размером «До», «После» и суммарным объёмом сэкономленного места.
* **Чистое логирование:** Весь технический вывод `FFmpeg` и `ab-av1` записывается в файл `latest.log` (перезаписывается при каждом запуске), не засоряя экран терминала.
* **Прогресс на панели задач Windows:** Нативная индикация процесса прямо на иконке приложения в панели задач (пульсация при анализе VMAF, точный процент сжатия, зелёный индикатор завершения, жёлтый при пропуске и красный при ошибке).

#### 6. 🎚️ Гибкая настройка качества (пресеты VMAF и переопределение)
* **Три пресета целевого качества:** Выбор между `High` (VMAF 95 — неотличимо от оригинала / подходит для загрузки на YouTube), `Balanced` (VMAF 92 — оптимальный баланс размера и картинки для архива) и `Compact` (VMAF 88 — максимальная экономия места).
* **Точечное переопределение для файлов:** После вывода таблицы плана можно интерактивно отметить нужные файлы галочками и задать им индивидуальный уровень качества — программа автоматически пересчитает выбор движка (GPU/CPU) под новые параметры.

#### 7. 🔄 Встроенное автообновление и таймер ETA
* **Обновление в один клик:** При запуске проверяет наличие новых версий на GitHub Releases, скачивает обновление с отображением скорости и прогресса и перезапускает программу с сохранением переданных файлов.
* **Прогноз оставшегося времени:** Отображает примерное время до завершения (`eta mm:ss`) прямо рядом с полосой прогресса для каждого файла.
* **Умный прогноз времени и самообучение:** Показывает расчётное время сжатия (`Est. Time`) в таблице плана с учётом разрешения, FPS и модели вашего CPU/GPU. Автоматически калибрует коэффициенты скорости локально и (по желанию) синхронизирует анонимные метрики с общей базой.

#### 8. ⏰ Многофункциональное меню после обработки
* **Интерактивное меню после сжатия:** После завершения обработки можно в один клик открыть готовый файл в Проводнике Windows, сжать новую партию файлов без перезапуска программы или безопасно выйти (с защитой от случайного закрытия окна).

---

## 🗺️ Roadmap
- [x] Автоподбор CRF по метрике VMAF
- [x] Балансировка нагрузки GPU / CPU
- [ ] Автоопределение поддержки NVENC AV1 на любом ПК
- [ ] Поддержка аргументов командной строки (CLI-флаги)
- [x] Возможность настройки уровня качества сжатия (VMAF)
- [x] Автоматическая проверка обновлений через GitHub Releases
- [ ] Палитра команд

---

## 🚀 Как пользоваться
1. **Запуск через контекстное меню Windows (самый быстрый):**
   Нажмите ПКМ по любому видеофайлу, папке или пустому месту внутри папки в Проводнике и выберите **Compress with v1ab** *(если включено при первой настройке)*.
2. **Запуск через Drag-and-Drop:**
   Перетащите нужные видеофайлы или папку с видео мышкой прямо на `v1ab.exe`.
3. **Запуск двойным кликом:**
   Запустите `v1ab.exe` и вставьте путь к файлу или папке в консоль.
4. Выберите стрелками на клавиатуре:
   * Режим сжатия (`Auto`, `Speed` или `Quality`).
   * Целевое качество VMAF (`High`, `Balanced` или `Compact`).
   * Выходной контейнер (`.mkv` или `.mp4`).
   * Нужно ли удалить исходные файлы после успешного сжатия (`y/n`).
5. Проверьте таблицу плана (при необходимости переопределите качество для отдельных файлов) и запустите сжатие.

## 💾 Установка

* **Загрузка архива** Скачайте архив из последнего релиза и распакуйте его в удобную вам директорию (внутри должны быть `.exe`, директория `Tools` и `.pdb` файл)

---

## 🧪 Бета-тестеры
Спасибо за помощь в тестировании и поиске ошибок:
* [@arseniy-debug](https://github.com/arseniy-debug)
* [@fydg2901-maker](https://github.com/fydg2901-maker)

---

## 📄 Лицензия и стороннее программное обеспечение

* Исходный код **v1ab** распространяется по лицензии **MIT License**.
* Предварительно созданные архивы выпусков содержат сторонние инструменты CLI:
  * **ab-av1** от Alex Heretic — под лицензией [MIT License](https://github.com/alexheretic/ab-av1/blob/main/LICENSE).
  * **FFmpeg** (Полная сборка от gyan.dev) — под лицензией [GNU GPL v3](https://www.gnu.org/licenses/gpl-3.0.html). Исходный код FFmpeg доступен по адресу [ffmpeg.org](https://ffmpeg.org/download.html).
