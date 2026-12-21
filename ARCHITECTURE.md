# USB Safe Import architecture

This map describes the current checkout. Use [STATUS](docs/STATUS.md) for verified evidence and [WORK-TREE](docs/WORK-TREE.md) to locate files for a task.

## Projects

| Project | Responsibility | Dependencies |
| --- | --- | --- |
| `UsbGuard/` | .NET 8 Windows Forms application; device management and safe-import demo. | SQLite, System.Management, bundled pinned fixtures, Windows APIs. |
| `UsbGuard.Worker/` | Separate AppContainer process validating pinned PNG, PDF and Office profiles and returning bounded output. | .NET 8 Windows drawing APIs; started by the application. |
| `UsbGuard.Tests/` | xUnit tests for core policy, fixture import, repository, audit, Helper and Sandbox state. | Links selected `UsbGuard/Core` and Worker sources, fixtures and SQLite; does not start WinForms. |
| `tools/` | Local build, affected-test verification and Windows Sandbox smoke commands. | PowerShell, .NET SDK; see [build/test entry point](UsbGuard/README.md#build-và-chạy). |

`UsbGuard.csproj` builds the Worker via a project reference without referencing its assembly, then copies the Worker output alongside the application.

## Application modules and dependencies

| Module | Entry points and responsibilities | Uses |
| --- | --- | --- |
| UI | `Program.cs`, `UI/MainForm.cs`, `MainForm.Devices.cs`, `MainForm.Demo.cs`; initializes services, renders decisions and coordinates demo actions. | Core services below. |
| USB lifecycle | `Core/UsbMonitor.cs`, `IUsbDeviceSource.cs`, `UsbDeviceIdentity.cs`, `AttachmentSessions.cs`; observe devices and volumes, identify physical attachments and track session state. | Windows WMI/PnP, device models. |
| Device decisions | `Core/DevicePolicy.cs`, `DeviceTrustStore.cs`; evaluate access and persist remembered trust. | Device/session snapshots, SQLite. |
| Demo intake | `Core/DemoFixtures.cs`, `DemoFixtureManifest.cs`, `DemoImport.cs`, `UsbRootFiles.cs`, `LabPngSnapshot.cs`, `FixtureScanEngine.cs`, `LabPngWorkerHost.cs`, `LabWorkerOutput.cs`; validate pinned fixtures, verify the selected USB root handle, scan and rebuild supported outputs. | Defender, optional VirusTotal hash lookup, AppContainer Worker, repository, fixture manifest. |
| Persistence and audit | `Core/DemoRepository.cs`, `DemoAudit.cs`, `DemoReportPdf.cs`; stage and commit runs, verify stored outputs, manage view leases, audit events and PDF export. | SQLite, fixture manifest, Sandbox configuration/state. |
| Sandbox viewer | `Core/SandboxLauncher.cs`, `SandboxSessionProbe.cs`; generate WSB configuration, launch when idle and check session closure. | Repository lease, Windows Sandbox availability and CLI. |
| Helper policy core | `Core/Helper/HelperAuthorization.cs`, `HelperTransactions.cs`, `SqliteHelperJournalStore.cs`; authorize changes and model journaling, transactions and rollback through backend interfaces. | Policy plan, backend and journal abstractions. |
| Other app services | `Core/Database.cs`, `Authenticator.cs`, `Policy.cs`, `Scanner.cs`, `Cdr.cs`, `Models.cs`; app settings, authentication, policy/scanning primitives and common models. | SQLite, Windows APIs and configured scanning services. |

## Runtime flows and boundaries

- Device management: `UsbMonitor` → identity/session tracking → `DevicePolicy` and remembered trust → device UI.
- Demo import: selected pinned fixtures → `DemoImport` → rule and Defender checks → Worker via `LabPngWorkerHost` → validated output → `DemoRepository` and audit → result UI.
- Viewing: verify stored outputs → create view lease and read-only share → `SandboxLauncher` → observe closure using `SandboxSessionProbe` → update repository state.
- The Worker runs in an AppContainer via `WorkerAppContainer` with a Job Object, deadline and output bounds. Treat those controls according to their actual guarantees; follow the demo fixture-only intake boundary.
- Helper policy core logic has automated tests. Real Group Policy, Explorer, WinForms and Windows Sandbox evidence is collected through the [Windows lab workflow](docs/WINDOWS-LAB-WORKFLOW.md).

## Navigation and verification

- Use [WORK-TREE](docs/WORK-TREE.md) for the exact source/test paths and evidence for a task.
- Use [Run.ps1](tools/Run.ps1) for the documented local build/test commands. [Test-Affected.ps1](tools/Test-Affected.ps1) handles cached PASS results and affected test classes.
- Record task decisions and evidence in the existing [handoff workflow](WORKFLOW.md#task-completion); update this architecture map when module boundaries or dependencies change.
