# PC Tools

Five small Windows apps. Each is one C# file or a few, with a web page for the window (WebView2).

- Recorder records the whole screen or one window, with computer sound and several microphones mixed together.
- PDF opens, edits, merges and converts PDF files on the PC.
- Passwords is a password manager that keeps everything on the PC.
- Fix finds missing drivers and stuck printers and repairs them.
- Assist answers PC questions on the device, in English and Sinhala.

## Build

You need Windows 10 or 11. The C# compiler that comes with Windows is enough.

```
powershell -ExecutionPolicy Bypass -File build\build.ps1
```

The first run downloads WebView2 from NuGet. The apps land in `kit`.

Fix asks for administrator rights because it installs drivers. Try it on a PC you can afford to repair. Assist can pass a question to an IT helpdesk service, and that service isn't in this repo.

Made by Yuwan Kavindu with Claude Code. Inter, PDF.js and the other bundled parts keep their own licences.
