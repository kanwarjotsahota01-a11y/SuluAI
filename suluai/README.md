# SULUAI 1.0.0 — Windows preview

**HXPPY • Your voice. Your AI. Your computer.**

An independent MIT-licensed fork of [Freefall](https://github.com/walidboulanouar/freefall). See [UPSTREAM.md](UPSTREAM.md) and [LICENSE](../LICENSE) for attribution.

## Windows packages

A Windows build workflow creates the setup EXE and self-contained portable ZIP. Downloads appear under this repository's Releases only after a successful build. The core is the original Windows preview, so do not expect all macOS GUI features.

- SuluAI-Setup-v1.0.0-x64.exe (per-user installer)
- SuluAI-Portable-v1.0.0-x64.zip (extract and open SuluAI.exe)
- SHA256SUMS.txt

The preview opens a native black-and-red Windows dashboard. Demo mode uses a simulated screen, real runs require a private app target and explicit capture consent, and the Stop button closes only the owned task processes. Cloud model providers require credentials and may incur charges; local model servers are separate. Background mode is limited to the bound application and risky actions are refused by the headless safety gate. Windows Drive, Windows voice/live and the macOS companion are not integrated into this preview.

## Build

Run the SULUAI Windows workflow from the Actions tab. It stages the verified upstream Windows engine, builds the .NET WinForms launcher, runs the offline demo, creates the Inno Setup EXE and Portable ZIP, and publishes preview assets only after checks. Standard Windows 11 x64; laptop-specific GPU and live provider performance remain untested.

## Punjabi setup

ZIP nu poora extract karo, fer SuluAI.exe kholo. Pehlan fake:demo select karke "hi" test karo. Real task layi apna model te app name (jiven notepad) likho. Screen sharing di permission sirf apni marzi naal deo. Stop button jaan Esc do vaar dabao.
