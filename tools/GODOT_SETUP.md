# Local setup facts for this machine (updated 2026-12-15)

## .NET SDK

- System install in `C:\Program Files\dotnet`: SDK **11.0.101** is what the project uses now.
  `dotnet` on the PATH resolves to it.
- The project targets `net11.0` (both `ArannaLike.csproj` and `tests/Core.Tests`). Godot 4.8's
  `GodotSharp 4.8.0` package still ships a `net10.0` assembly, which a `net11.0` project can
  reference, and `GodotPlugins.runtimeconfig.json` uses `rollForward: LatestMajor`, so the
  Godot .NET host loads the net11 assembly with runtime 11.
- The local SDK 10 install (`S:\Deepseek\tools\dotnet10`), its shim and the PowerShell
  profile function were removed. SDK 9 entries still visible in `C:\Program Files\dotnet`
  are system-wide and pre-existing (no admin rights to remove them, left untouched).

## Godot .NET (C#) — in S:\Deepseek\tools

The standard build (`S:\Godot_v4.8-stable_win64.exe`) has no C# module: it refuses `.cs` with
`No loader found for resource`. The official **.NET build** is required:

- `S:\Deepseek\tools\godot-mono\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe`
  (and `Godot_v4.8-stable_mono_win64.exe` in the same folder)
- Source: https://github.com/godotengine/godot/releases/tag/4.8-stable
  asset `Godot_v4.8-stable_mono_win64.zip`

## Build and run

```powershell
cd S:\Deepseek\godot_TheForgottenPath
& 'C:\Program Files\dotnet\dotnet.exe' build ArannaLike.csproj -nologo
& 'S:\Deepseek\tools\godot-mono\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe' `
  --path S:\Deepseek\godot_TheForgottenPath
```

Tests (34, no Godot needed):

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' run --project S:\Deepseek\tests\Core.Tests\Core.Tests.csproj --nologo
```

Headless smoke test (content + simulation, no rendering):

```powershell
& 'S:\Deepseek\tools\godot-mono\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe' `
  --headless --path S:\Deepseek\godot_TheForgottenPath res://scenes/SmokeTest.tscn --quit-after 1200
```

### In restricted sessions

When `%TEMP%` / `%USERPROFILE%\.dotnet` are not writable (some sandboxed shells), point dotnet
at the local temp/home before building:

```powershell
$env:DOTNET_CLI_HOME = 'S:\Deepseek\tools\dotnet-home'
$env:TMP = 'S:\Deepseek\tools\tmp'; $env:TEMP = 'S:\Deepseek\tools\tmp'
$env:NUGET_PACKAGES = 'S:\Deepseek\tools\nuget-packages'
```

In a normal terminal these are not needed.

### Known harmless log noise

`user://logs`, `user://shader_cache`, root-certificate and editor-settings writes fail in this
restricted profile; they do not affect gameplay.

### Asset reimport after adding .glb files

```powershell
& <godot-mono-console.exe> --headless --path S:\Deepseek\godot_TheForgottenPath --import
```

If a Kenney GLB imports without textures, delete its `.glb.import` + `.godot/imported/<name>*`
and re-run the import: Godot only links the texture when `Textures/colormap.png` exists at
import time.
