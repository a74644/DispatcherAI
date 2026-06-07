# DispatcherAI — Field Operations Dispatch Agent

An AI agent built for the **Microsoft Agents League @ AI Skills Fest 2026** hackathon.

## What it does

DispatcherAI takes a field operation request (site, shift, role, priority) and
autonomously produces a conflict-free guard dispatch plan through multi-step reasoning:

1. Checks site risk level and buffer requirements
2. Queries available guards by role
3. Ranks candidates by travel time to site
4. Checks every candidate for scheduling conflicts
5. Assigns the closest conflict-free guards
6. Sends dispatch notifications
7. Produces a fully documented plan with all decisions explained

## Tech stack

- **Microsoft Azure AI Foundry** — hosted agent runtime
- **Microsoft Agent Framework 1.9** — .NET agent SDK (`Microsoft.Agents.AI`)
- **Azure OpenAI gpt-4.1-mini** — reasoning model
- **.NET 10** — runtime

## Tracks

- ✅ Reasoning Agents (Microsoft Foundry)

## Scenarios demonstrated

| Scenario | Site | Role | Priority | Result |
|---|---|---|---|---|
| REQ-001 | HCL Tech Park | SIA_DOOR | HIGH | FULLY_STAFFED — conflict detected on G006, 3 guards assigned (2 required + 1 buffer) |
| REQ-002 | Dmart Naini | PATROL | LOW | FULLY_STAFFED — boundary conflict on G005, G008 assigned |
| REQ-003 | Railway Station | CCTV | HIGH | PARTIAL — only 2 CCTV guards exist in roster, insufficient for 3+1 required |

## Architecture

![Architecture Diagram](./docs/dispatcherai_full_architecture.svg)

## How the agent reasons

The agent is given a strict 7-step mandatory process enforced in the system prompt:

1. `get_site_priority` — determine risk score and guard buffer recommendation
2. `get_available_guards` — fetch role-matched, non-leave candidates
3. `get_travel_time` — called for **every** candidate, no exceptions
4. Sort all candidates by travel time ascending
5. `check_conflict` — called for **every** candidate, even when already staffed
6. Assign closest conflict-free guards (HIGH sites get +1 buffer guard)
7. `send_dispatch_notification` — called for every confirmed assignment, including PARTIAL

## Live output features

The terminal output is structured for demos:

- **Cyan** — tool call invocations (`[TOOL →]`)
- **Yellow** — tool results
- **Red** — conflicts detected
- **Green** — clear checks and confirmed assignments
- **DISPATCH BOARD** — boxed summary printed after each scenario with assignments, conflicts, and final status

## Running locally

**Linux / macOS**
```bash
export FOUNDRY_ENDPOINT="https://YOUR-RESOURCE.services.ai.azure.com/api/projects/YOUR-PROJECT"
export FOUNDRY_MODEL="gpt-4.1-mini"
dotnet run
```

**Windows (PowerShell)**
```powershell
$env:FOUNDRY_ENDPOINT="https://YOUR-RESOURCE.services.ai.azure.com/api/projects/YOUR-PROJECT"
$env:FOUNDRY_MODEL="gpt-4.1-mini"
dotnet run
```

Requires `az login` (Azure CLI) for `DefaultAzureCredential` to authenticate.

## Agent reasoning trace (example — Scenario 1)

```
[TOOL →] get_site_priority(siteId=S001)
[TOOL ←] SITE:S001 PRIORITY:HIGH SCORE:100 BUFFER:1

[TOOL →] get_available_guards(requiredRole=SIA_DOOR, ...)
[TOOL ←] G001 G006 G009 G010 G011

[TOOL →] get_travel_time(guardId=G009, siteId=S001)  →  8 min  (closest)
[TOOL →] get_travel_time(guardId=G001, siteId=S001)  →  25 min
...

[TOOL →] check_conflict(guardId=G006, ...)
[TOOL ←] CONFLICT: G006 booked at S004 12:30–17:30   ← rejected

[TOOL →] send_dispatch_notification(guardId=G009, ...)
[TOOL →] send_dispatch_notification(guardId=G001, ...)
[TOOL →] send_dispatch_notification(guardId=G011, ...)

STATUS: FULLY_STAFFED
```

## Project structure

```
DispatchAgent/
├── Agent/
│   └── DispatchAgent.cs       # agent runner, tool interception, streaming
├── Data/
│   └── SeedData.cs            # guards, sites, bookings, travel matrix
├── Models/
│   ├── DispatchRequest.cs     # input record
│   └── DispatchPlan.cs        # output record (populated from tool results)
├── Tools/
│   ├── RosterTool.cs          # get_available_guards
│   ├── RouteTool.cs           # get_travel_time
│   ├── ConflictTool.cs        # check_conflict
│   ├── PriorityTool.cs        # get_site_priority
│   └── NotifyTool.cs          # send_dispatch_notification
└── Program.cs                 # 3 demo scenarios, DISPATCH BOARD printer
```
