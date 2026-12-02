# Аудит графики, FSR и предварительной компиляции pipeline

## Объём и подтверждения

Аудит прослеживает исходный код ветки `feat/raza-memory` через Rust runtime, D3D12 host renderer, HLE адаптер FidelityFX, WPF launcher, командную строку и скрипты запуска. Он включает статический просмотр исходников, сборки, модульные тесты и runtime smoke test Series X. Мы не утверждаем, что периодические чёрные кадры, пропавшие ресурсы или низкий FPS исправлены без воспроизводимого захвата проблемной сцены.

Локально проверен установленный AMD FSR SDK 2.4.0. DX12 loader экспортирует `ffxConfigure`, `ffxCreateContext`, `ffxDestroyContext`, `ffxDispatch` и `ffxQuery`. Authenticode подтвердил действительные подписи AMD у loader, upscaler и frame-generation DLL. Официальный SDK содержит FSR Upscaling 4.1.2, Frame Generation 4.0.2 и fallback FSR 3.1.6 ([обзор SDK](https://gpuopen.com/amd-fsr-sdk/), [руководство API loader](https://gpuopen.com/manuals/fsr_sdk/getting-started/ffx-api/)).

## Путь данных

```text
вызовы API игры
  -> victory-hle (Xbox HLE и адаптер ABI FidelityFX)
  -> victory-gpu (D3D12 ресурсы, дескрипторы, command lists, очереди, fences)
  -> host D3D12 device / DXGI presentation
  -> AMD FSR loader -> выбранный подписанный effect provider
```

В host renderer уже есть retirement ресурсов после завершения submission, аварийное освобождение памяти, учёт текстур и дескрипторов, staging загрузки, DXGI presentation, управление D3D12 debug layer и сбор DRED. Наличие этих механизмов само по себе не доказывает, что конкретный визуальный дефект устранён.

## Реализовано в этом изменении

- Upscaling и frame generation загружают entry points API из подписанного `amd_fidelityfx_loader_dx12.dll`. Loader находит отдельные effect DLL. Runtime проверяет наличие выбранной effect DLL перед включением адаптера.
- WPF launcher и резервный WinForms диалог сохраняют выбор Series X или Series S и передают выбранную модель в runtime. Профиль 4K, доступный только для Series X, отключается для Series S. Также сохраняются переключатель host PC FidelityFX и проверяемый для конкретной сборки профиль Series X 4K. Патч 4K по-прежнему проверяет точную идентичность executable и ожидаемые байты перед изменением образа в памяти. Отключение host provider возвращает исходный путь upscaler игры; это **не** означает, что сама игра перестаёт масштабировать изображение.
- Frame Generation запрашивает FSR 4.0.2, если adapter сообщает оба нужных ML и swap-chain provider; иначе выбирается provider FSR 3 из SDK. Launcher отключает Frame Generation, если host FidelityFX выключен или отсутствуют обязательные файлы. Ошибки создания provider обрабатываются безопасно: Frame Generation выключается, обычная presentation продолжается.
- `warm --all-known` явно прогревает все pipeline, известные и восстанавливаемые `known_pipelines`; `--used` остаётся доступен и не может использоваться вместе с `--all-known`. GUI запускает all-known режим и показывает счётчик и процент выполнения.

## Ограничения и незавершённая работа

- Нельзя найти варианты shader, с которыми runtime ещё не встречался. «Все известные» означает текущую восстанавливаемую базу runtime, а не все возможные pipeline игры.
- Существующая база warm и pipeline library не хранят универсальный рецепт для произвольного, ещё не встреченного DXIL. Новая команда не делает вид, что может его восстановить.
- Отдельный регулятор резкости не добавлен: адаптер сейчас передаёт настройки FSR из dispatch игры. Для отдельного регулятора нужно проверить точную семантику provider и безопасный способ переопределения.
- Frame Generation переключается на FSR 3, когда provider 4.x отсутствуют при опросе adapter. Если выбранный provider позже не создаст proxy/context или завершит dispatch ошибкой, существующий safe fallback отключит Frame Generation; переключения на другой provider в середине сессии нет.
- Для расследования чёрного изображения и неполной загрузки texture/mesh нужно воспроизведение с `VICTORY_D3D12_DEBUG` и DRED, соответствующий runtime log и capture проблемной сцены. Статический просмотр кода не может определить, какой ресурс или fence вызвал конкретный сбой.
- Не заявляется измеренное улучшение RAM/VRAM, FPS, загрузки GPU cores, времени upload или загрузки сцен. Для этого нужны сопоставимые runtime captures на целевом компьютере.
- Бинарные файлы SDK не включаются в исходники. Для release bundle подписанные AMD DLL нужно положить в каталог `fidelityfx`; SDK распространяется отдельно на своих условиях.

## Проверки

Проверка исходников: `cargo fmt --all -- --check`, `cargo test --offline --locked -p victory-gpu --lib -- framegen::`, `cargo test --offline --locked -p victory-hle --lib -- fidelityfx`, `cargo test --offline --locked -p xtask` и `cargo xtask policy`. Сборка: `cargo build --release --offline --locked -p victory` и `dotnet publish tools\launcher\Razda4aLauncher.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true`.

Проверка runtime выполняется отдельно: подтвердить provider в логах, сравнить native FPS отдельно от displayed FPS, проверить успешные asset uploads, отсутствие D3D12 validation errors и device removal на одинаковой сцене и настройках до/после. Нельзя объявлять warmup завершённым для неизвестных pipeline или считать графические дефекты исправленными до этой проверки.

## Runtime smoke test

Упакованный запуск Series X выбрал D3D12 adapter AMD Radeon RX 9060 XT и оставался активным во время наблюдения. В логе указано 819 загрузок texture (199 MB) и 16 draw за кадр в наблюдаемом интервале. Также повторялись предупреждения о нереализованных device methods в слотах `0x218` и `0x1c8`, а один dispatch был отброшен из-за отсутствующего host pipeline. Эти проблемы renderer остаются нерешёнными. Запуск не включал D3D12 debug validation и не подтвердил достижение игрового процесса. Полный лог остаётся в каталоге `logs` локального runtime bundle и исключён из Git, поскольку получен при запуске локальных файлов игры.
## Результаты проверок

- Release build (`cargo build --release --offline --locked -p victory`): успешно.
- Диагностическая сборка (`cargo build --profile diag --offline --locked -p victory --features diagnostics`): успешно.
- Публикация launcher (`dotnet publish tools\launcher\Razda4aLauncher.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist`): успешно, включая выбор Series X/S.
- Целевые тесты: `victory-gpu` framegen — 6 успешно; `victory-hle` FidelityFX — 5 успешно; `xtask` — 11 успешно. `cargo xtask policy` пройден (324 файла).
- В полном workspace ранее прошло 465 тестов, 36 пропущены и 3 упали в неизменённых тестах: `descriptor::host::tests::views_off_their_elements_get_a_copy_of_their_bytes`, `host::refresh_tests::only_what_differs_goes_up` и `residency::tests::dxgi_auto_vram_tier_classification_and_policies`. Целевые успешные тесты не скрывают эти сбои.
- `cargo fmt --all -- --check` по-прежнему показывает существующие нарушения форматирования в нетронутых файлах; форматирование всего репозитория не запускалось.
