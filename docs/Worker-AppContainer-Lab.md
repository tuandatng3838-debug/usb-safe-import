# GH-1 Windows Worker checkpoint

The demo sends two pinned PNGs, a two-page PDF, a plain-text DOCX, a values-only XLSX, and a text-only PPTX over stdin. The Worker checks each input hash before decoding. The host verifies the PNG pixel and output hashes before publication. For the PDF, the Worker renders the pages and returns exactly 1,843,200 RGB bytes. For Office fixtures, the Worker reads the required OOXML parts and returns bounded UTF-8 data. The host verifies the payload hash and rebuilds DOCX paragraphs, typed XLSX cells, or the two text boxes on one PPTX slide. Before sharing a rebuilt document, the host checks its recorded output hash and audit chain. The launch uses a fresh AppContainer profile and two inherited pipe handles. The host verifies the profile SID and zero token capabilities and assigns the suspended process to a single-process, 512 MiB Job Object before resuming it. Any launch or isolation setup error fails the import.

## Windows smoke

Use a standard Windows user in PowerShell at the root of a Windows-accessible checkout. Use the pinned .NET SDK 8.0.428 and a machine with the .NET 8 Windows Desktop Runtime. The smoke creates its own temporary profile, Worker code directory, synthetic sentinel and ephemeral IPv4 loopback listener.

```powershell
$version = dotnet --version
if ($LASTEXITCODE -ne 0 -or $version -ne '8.0.428') { throw "Expected .NET SDK 8.0.428, got $version" }
dotnet test UsbGuard.Tests/UsbGuard.Tests.csproj -c Release --verbosity minimal
if ($LASTEXITCODE -ne 0) { throw "Existing tests failed" }
dotnet build UsbGuard/UsbGuard.csproj -c Release --verbosity minimal
if ($LASTEXITCODE -ne 0) { throw "Application build failed" }
dotnet run --project tools/AppContainerSmoke/AppContainerSmoke.csproj -c Release
if ($LASTEXITCODE -ne 0) { throw "AppContainer smoke failed" }
```

The smoke rejects modified PNG, PDF, DOCX, XLSX, and PPTX bytes and the text fixture. It verifies 36,864 RGBA bytes and the pinned output SHA-256 for each approved PNG, the PDF's RGB payload size, and the expected DOCX, XLSX, and PPTX payload hashes. It runs the same Worker executable outside AppContainer before and after the isolated probe, with the same sentinel, allowed environment and IPv4 loopback listener. Each control must read the sentinel and establish a connection that the listener accepts.

The isolated run must report `File=DENIED`. The listener watches throughout the isolated run and for one second after Worker exit. Any accepted or pending connection fails the smoke. `Loopback=DENIED` records an explicit socket access denial. `Loopback=TIMEOUT` with an empty accept queue records no connection observed within the deadline. Unexpected output, socket errors or Worker exit codes fail the smoke.

## Windows evidence

On 2026-12-09, the Task 7 checkpoint based on `b93f97f` ran under an unelevated Windows 11 Enterprise 26100 process using .NET SDK 8.0.428. Release build succeeded with zero warnings and errors, all 76 existing tests passed, and the smoke exited 0. Both approved fixtures matched the pinned output, the modified PNG and text fixture were rejected, and both host controls connected. The isolated Worker returned `File=DENIED` and `Loopback=TIMEOUT`. The listener accepted no isolated connection during the observation window.

The local SDK initially returned `MSB4242` because its Mono workload manifest referenced a missing Emscripten dependency. The checks above used `$env:MSBuildEnableWorkloadResolver = 'false'` in the test PowerShell process. These projects build without optional workloads.

## Win32 error 203

A Windows comparison in a disposable copy rebuilt the smoke from scratch for each variant. Removing only the child's `LOCALAPPDATA` reproduced `ERROR_ENVVAR_NOT_FOUND` (203) at `CreateProcessW` on the first approved PNG, after profile creation and with the broker's own `LOCALAPPDATA` set. Removing all three profile entries reproduced the same failure. Removing `TEMP` or `TMP` individually passed, and restoring all three passed. The Worker environment uses `GetAppContainerFolderPath` to supply a profile-scoped `LOCALAPPDATA` and paths for `TEMP` and `TMP`.
