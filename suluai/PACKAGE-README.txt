SULUAI 1.0.0 - Windows x64 preview by HXPPY
An independent fork of Freefall (MIT). See LICENSE.txt.
Portable: extract the entire ZIP into a new folder and open SuluAI.exe.
Installer: run SuluAI-Setup-v1.0.0-x64.exe, then open SULUAI in Start.
No global Python, Rust, .NET, CMD or PowerShell setup is required.

Start with fake:demo and task "hi". It uses a simulated screen and cannot act.
For actual tasks, select a supported provider:model and (if needed) an API key.
Cloud providers may charge you; local Ollama/LM Studio must be installed separately.
Enter a private target app's executable name, e.g. notepad, and use Dry run first.
The GUI requests screen-sharing consent for every real task. Background acts
only on the bound target; commands that require approval are refused by the
upstream headless client. Press Stop or Esc twice to stop.
Native Windows Drive, Windows voice/Live and the macOS floating companion
are not included in this preview; upstream code is preserved in the repository.
This build is unsigned unless a future signing process is configured.
Files and local task history may be stored under %LOCALAPPDATA%\SuluAI\data.
Keys entered in the UI are only passed to the owned brain process for the task.
