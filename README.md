# SmartBreak

A Windows 11 break timer that alternates short and long breaks and pauses during Kontur.Talk calls.

## Getting started

1. Download the Windows x64 ZIP and extract it in full. It includes the Windows app in `app/` and the Chrome and Edge extension in `extension/`. [Latest SmartBreak release](https://github.com/rinya1608/smart-break/releases/latest)
2. Run `app/SmartBreak.exe`. Click the SmartBreak icon in the system tray to open settings. If the icon is hidden, click the arrow next to the clock.
3. By default, SmartBreak schedules a 3-minute break after 45 minutes of work. Every fourth break lasts 10 minutes. You can change all four values under **Schedule** (**Расписание**).
4. You can postpone each break once by 5 minutes from the tray menu or the break screen. To exit the break screen early in an emergency, hold its exit button for five seconds. Windows plays a system sound when the break timer ends.

In **General** (**Основные**), you can start SmartBreak when you sign in and show the time remaining in the tray. Under **Monitor** (**Монитор**), choose which display to use for the break screen.

To switch between Russian and English, open **General** (**Основные**), select **Interface language** (**Язык интерфейса**), and click **Save** (**Сохранить**). The app switches language immediately and remembers your choice after you quit.

**Reset all breaks** (**Сбросить все перерывы**) in the tray menu ends the current break, cancels any postponed break, and starts a full work interval. It resets the count toward the next long break and preserves the current pause or call state.

## Break exercises

Each short break focuses on neck, back, eye, or leg exercises, or meditation. The prompts change every 20 seconds and loop through the group. The next short break starts a different group.

A long break cycles through neck, back, eye, and leg exercises, followed by meditation. Each prompt stays on screen for 20 seconds. Choose **Hide exercises** (**Скрыть упражнения**) to hide prompts for the rest of the current break while the timer keeps running.

Move slowly within a comfortable range. Stop if you feel pain or dizziness. [NHS neck and shoulder exercises](https://www.dynamichealth.nhs.uk/help-and-advice/neck-pain/), [NHS neck movement guidance](https://leaflets.ekhuft.nhs.uk/neck-pain-injury-aftercare-advice/html/).

## Kontur.Talk calls

1. Open **Advanced settings** (**Дополнительные настройки**) in SmartBreak and click **Connect** (**Подключить**) under **Kontur.Talk**. This registers the local connection with Chrome and Edge for your Windows account.
2. Open `chrome://extensions` or `edge://extensions`, turn on **Developer mode**, choose **Load unpacked**, and select the `extension` folder from the extracted SmartBreak ZIP.
3. Open your Kontur.Talk site and click the SmartBreak extension icon on that tab. Choose **Allow access to this Talk site** (**Разрешить доступ к этому сайту Толка**), confirm the browser prompt, and reload the tab. SmartBreak and the extension popup show the connection status.

On `ktalk.ru` sites you grant access to, the extension reads the meeting controls and sends the call status to SmartBreak through Native Messaging. SmartBreak hides the full-screen break during a call. If a break is already due, it starts one minute after you leave. The pause stays in effect if the browser connection drops during a call. To pause manually, choose **On a call** (**На созвоне**) from the tray menu or break screen. You can clear it from the tray after the call.

Click **Connect** again if you move the app folder. Your organization may restrict loading unpacked extensions in a managed browser.

## TickTick tasks during breaks

1. Open **Tasks** (**Задачи**) in SmartBreak settings and click **Sign in to TickTick** (**Войти в TickTick**).
2. Sign in through your browser, grant access, and return to SmartBreak. Windows Credential Manager stores the credentials.
3. The break screen shows incomplete tasks that are due today or overdue. The list refreshes in the background. **Disconnect TickTick** (**Отключить TickTick**) removes the list and clears the credentials SmartBreak saved.

For a manual connection, expand **Connect with an API token** (**Подключение по API-токену**). In TickTick on the web, click your avatar at the top left and go to **Settings → Account and Security → API Token**. Create a token, paste it into SmartBreak, and click **Connect with token** (**Подключить по токену**). [TickTick help](https://help.ticktick.com/articles/7438129581631995904)

## Updating

Quit SmartBreak from the tray menu. Copy the files from the new `app` and `extension` folders into their corresponding installed folders, then launch `SmartBreak.exe`. Open the browser's extensions page and click reload on the SmartBreak card. If the extension asks for site access, grant it and reload the Kontur.Talk tab before your next call.

## Building from source

Install the .NET 10 SDK on Windows. These PowerShell commands publish the self-contained Windows x64 app and copy the browser extension into `dist/SmartBreak`.

```powershell
dotnet publish src/SmartBreak.App/SmartBreak.App.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist/SmartBreak/app
New-Item -ItemType Directory -Force dist/SmartBreak/extension | Out-Null
Copy-Item -Recurse -Force extension/* dist/SmartBreak/extension
Copy-Item README.md dist/SmartBreak/README.md
Copy-Item LICENSE dist/SmartBreak/LICENSE
```

## Project layout

- `src/SmartBreak.App` contains the Windows app and its browser and TickTick integrations.
- `src/SmartBreak.Core` defines the break schedule, settings, and exercises.
- `extension` contains the Chrome and Edge extension for Kontur.Talk.
- `tests` covers scheduling, the extension, and the connection between the browser and the app.

## Running tests

Use the .NET 10 SDK and Node.js. The Windows smoke test uses the published app from `dist/SmartBreak/app`.

```powershell
dotnet run --project tests/SmartBreak.Tests -c Release
node --test tests/extension.test.cjs
node tests/windows-smoke.cjs
```
