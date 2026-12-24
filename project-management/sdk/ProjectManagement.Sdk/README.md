# ProjectManagement.Sdk

Standalone, storage-agnostic .NET 10 SDK for general-purpose project management and work tracking. It has no dependency on AIO-MCP or any filesystem/storage implementation.

## Contents

- `Domain/` — immutable records (`Project`, `Epic`, `Ticket`, `TicketContextEntry`, `Comment`, `StatusMessage`, `ResourceAssociation`, `ActivityEntry`, `ProjectSummary`, `EpicProgress`) plus enums and extensible constant sets.
- `Contracts/` — request models, paging (`PageRequest`, `PagedResult<T>`), filtering/query contracts (`TicketQuery`, `EpicQuery`, `ActivityQuery`, `TicketContextSearchRequest`, `ProjectSearchRequest`, `ProjectSearchResult`) and validation errors.
- `Abstractions/` — service interfaces, `IProjectStorageProvider`, `ITicketWorkflow`, `IEpicProgressCalculator`.
- `Services/` — default storage-agnostic service implementations built on `IProjectStorageProvider`:
  `ProjectManagementService`, `EpicService`, `TicketService`, `TicketContextService`, `CommentService`, `StatusMessageService`, `ResourceService`, `ActivityService`, `ProjectSearchService`, `DefaultTicketWorkflow`, `DefaultEpicProgressCalculator`.
- `Exceptions/` — `ProjectManagementException` hierarchy with stable `ErrorCode` values.
- `Validation/` — internal request/identifier/metadata validation and text helpers.

## Design

- Services are constructed from an `IProjectStorageProvider` and share process-wide project-scoped async locks per provider instance to keep read-modify-write operations consistent under concurrency.
- Keys are logical paths (`project.json`, `project.json` secondary as `projects/{id}.json`, `epics/{id}.json`, `tickets/{id}.json`, `comments/{id}.json`, `status-messages/{id}.json`, `context/{id}.json`, `resources/{id}.json`, `activity/{id}.json`). Providers own serialization and durability.
- Validation and reference integrity live in the SDK (`ValidationException`, `EntityNotFoundException`, `CircularReferenceException`, `InvalidStatusTransitionException`, `StorageProviderException`).
- Domain records implement value-based equality including collection/metadata properties.

## Usage

```csharp
using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Services;

// Supply any IProjectStorageProvider implementation.
IProjectStorageProvider storage = /* your provider */;
var activity = new ActivityService(storage);
var projects = new ProjectManagementService(storage, activity);
var tickets = new TicketService(storage, activity);
var context = new TicketContextService(storage, activity);

var project = await projects.CreateProjectAsync(new CreateProjectRequest { Name = "My Project" });
var ticket = await tickets.CreateAsync(new CreateTicketRequest { ProjectId = project.Id, Title = "Investigate options" });
await context.AddAsync(new AddTicketContextRequest
{
    TicketId = ticket.Id,
    Type = "Decision",
    Title = "Chosen approach",
    Content = "Selected option B because ..."
});
```

An optional `TimeProvider` can be passed to services for deterministic timestamps. Pass a custom `ITicketWorkflow` to restrict status transitions or an `IEpicProgressCalculator` to change epic progress calculation.

See `../README.md` for the full architecture, capability and workflow documentation.
