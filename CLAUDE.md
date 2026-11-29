# Pane
A custom Windows remote desktop: a WPF client (Pane) + a background host (Pane Host) for a PC
without built-in Remote Desktop. Encrypted, pairing-key gated, LAN auto-discovery.

## Run
- Build all: `pwsh scripts/build.ps1` -> single-file exes in `dist\`
- Host: built into Pane.exe ("Let this PC be controlled" installs it) | bare `distPaneHost.exe` | `PaneHost.exe --key` shows the key
- Client: `dist\Pane.exe`
- .NET 8 SDK lives at `%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe` (not on PATH globally).

## Test
`dotnet run --project tests/LoopbackTest -- 127.0.0.1 48901 <key> [mode]`  (start the host first)
Modes: (none)=JPEG+input, h264, monitor, clipboard (touches this PC's clipboard), audio (plays a quiet tone),
files, handoff, measure. Running bin\ exes directly needs DOTNET_ROOT=%LOCALAPPDATA%\Microsoft\dotnet.

## Folder map
- src/Pane.Protocol/ - shared wire protocol: SecureChannel (ECDH+AES-GCM), Messages, PairingKey, Discovery
- src/Pane.Media/ - shared media: H264Encoder (MF, hardware-first) / H264Decoder, Nv12 conversion, Audio (WASAPI)
- src/PaneHost/ - host: ScreenCapture (Desktop Duplication/Vortice), InputInjector (SendInput), Session, Installer
- src/Pane/ - WPF client: MainWindow (tabs+intro), GridView (tiles), RemoteView (live screen+input), dialogs
- tests/LoopbackTest/ - headless end-to-end protocol check
- scripts/build.ps1 - publishes the host then Pane.exe (host embedded in it)
- assets/ - logo (pane-logo.svg/.png) and app icon (pane.ico), wired as ApplicationIcon
- docs/ - architecture notes

## Rules
- Ports: TCP 48901 (session), UDP 48900 (discovery), TCP 48902 (pairing: automatic, local subnet only, NO prompt by owner decision, do not add one).
- Releases ship only Pane.exe. Bump Version in Directory.Build.props for each release (it drives host auto-upgrade). Pairing key is permanent in C:\ProgramData\PaneHost\config.json.
- Host + client are x64, self-contained single-file. Host and client both carry a PerMonitorV2 DPI manifest.
- AES-GCM nonces are per-direction counters with separate keys — never reuse a key+nonce; keep that invariant.
- Don't commit dist/ or src/Pane/embed/*.exe (generated). Never commit a real pairing key.

## Status
- Working end to end on loopback: handshake, JPEG frames, input, wrong-key rejection, 5s mouse soak all pass.
- Video is H.264 by default (protocol v3: hardware MF encoder, software fallback; JPEG tiles if either
  side can't). Monitor picker, system audio, and clipboard sync (text/images/files) are in. `--connect`. Client auto-reconnects. Global keyboard hook forwards Win/Alt+Tab to the
  remote while a session tab is foreground (mouse is the escape hatch). Host is headless; setup is windowless
  and shows the key in a dialog; installer sets UAC to auto-approve admin elevation.
- File transfer: drag files/folders onto the remote screen to send them to the other PC's
  Desktop\Pane Transfers; the "Files" panel browses the remote FS and downloads to Downloads\Pane Transfers.
  (Fs.cs protocol, FileService.cs on host; chunked 1 MiB streams.)
- Handoff: drag a VS Code window onto Pane (WindowDragHook.cs) or the "Hand off" button -> push the project
  (rebased to each PC's user profile) + its Claude session (~/.claude/projects/<encoded>) and open VS Code
  on the other PC. Protocol HandoffFile/HandoffFinish; host rebases to its profile + launches code.cmd.
- Quality button in the session toolbar cycles Balanced / Sharp / Smooth (MsgType.SetQuality -> host JPEG quality).
- Perf: JPEG frames decoded off the client UI thread; host adaptive quality + capture/encode pipelining; tall regions split into strips, JPEG
  encoded/decoded in parallel on both sides.
- Not yet field-tested on the two-PC setup with the v2 host (needs a one-time physical reinstall there).
