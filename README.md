# DispatcherAI — Field Operations Dispatch Agent

An AI agent built for the **Microsoft Agents League @ AI Skills Fest 2026** hackathon.

- **Track:** Reasoning Agents (Microsoft Foundry)
- **Microsoft IQ layer:** Foundry IQ — Responses API with `file_search` over a vector store for grounded, cited policy retrieval

## What it does

DispatcherAI autonomously produces conflict-free guard dispatch plans for field operation requests. Given a request (site, role, shift window, priority), it reasons step-by-step through availability, travel time, scheduling conflicts, SIA certifications, and fatigue limits — then produces a fully staffed plan or escalates.

When initial staffing falls short, a second AI agent takes over via **A2A handoff** and attempts three recovery strategies autonomously. No human intervention is required until a supervisor gate approves the final plan.

## Architecture

![DispatcherAI Architecture](docs/architecture.png)

<details>
<summary>Text-based Architecture Diagram (Fallback)</summary>

```
                    ┌─────────────────────────────────────────┐
                    │           AgentOrchestrator              │
                    │                                          │
  DispatchRequest ──► ValidateTool  (pre-agent hard reject)   │
                    │       │                                  │
                    │  SupervisorGate #1 — approve request     │
                    │       │                                  │
                    │  DispatcherAI ◄── Foundry / gpt-4.1-mini│
                    │       │  8-step mandatory tool pipeline  │
                    │       │  lookup_policy [Foundry IQ]      │
                    │       │                                  │
                    │  ┌────▼──────────────────────────┐       │
                    │  │  PARTIAL? → A2A handoff        │       │
                    │  └────┬──────────────────────────┘       │
                    │       │  A2AMessage (JSON payload)        │
                    │  ReplannerAI ◄── Foundry / gpt-4.1-mini │
                    │       │  3 recovery strategies            │
                    │       │                                  │
                    │  SupervisorGate #2 — approve plan        │
                    │       │                                  │
                    │  NotifyTool → AuditLogger (JSON log)     │
                    └─────────────────────────────────────────┘
```
</details>

## Foundry IQ integration

The `lookup_policy` tool (called at the start of every dispatch) uses **Foundry IQ** via the Responses API with `file_search`:

- Three policy files are indexed in a Foundry vector store: `site-risk-policy.md`, `certification-policy.md`, `shift-fatigue-policy.md`
- The agent calls `lookup_policy("site priority staffing rules")` before planning — the tool posts to the Foundry Responses API with `file_search` over the vector store
- Returns a grounded, cited answer: `POLICY_GROUNDED[FoundryIQ] (sources: site-risk-policy.md): ...`
- If Foundry is unavailable, the tool automatically falls back to local markdown search — the agent always gets grounded policy text

**Startup probe:** the app prints `[FoundryIQ] LIVE` or `[FoundryIQ] OFFLINE` on launch.

**Bootstrap:** if `FOUNDRY_VECTOR_STORE_ID` is not set and no `.foundry-vs-id` cache exists, the tool creates the vector store, uploads all KB files, and saves the ID locally — subsequent runs skip bootstrap entirely.

## Agent pipeline (per request)

1. **ValidateTool** — rejects malformed requests before any agent runs (invalid site, role, shift window)
2. **SupervisorGate #1** — human-in-the-loop: approve or reject the incoming request
3. **DispatcherAI** — 8-step mandatory reasoning loop:
   - `validate_request` → confirms request integrity
   - `lookup_policy` → grounds staffing rules from Foundry IQ vector store
   - `get_site_priority` → risk score and buffer guard requirement
   - `get_available_guards` → role-matched candidates for the shift window
   - `get_travel_time` (every candidate) → sort by proximity
   - `check_conflict` → reject any guard with an overlapping booking
   - `check_certification` → reject CERT_EXPIRED guards; warn on CERT_EXPIRING
   - `check_fatigue_limit` → reject guards at or over 10-hour daily limit
4. **A2A handoff** — if plan is `PARTIAL`, the orchestrator serialises the plan into an `A2AMessage` and hands off to `ReplannerAI`
5. **ReplannerAI** — attempts three recovery strategies in order:
   - `CROSS_ROLE`: PATROL guards can cover CCTV positions under policy
   - `SPLIT_SHIFT`: split the shift at midpoint, assign two guards to cover halves
   - `OFF_DUTY_CALL`: flag volunteers whose leave ends before shift start
6. **SupervisorGate #2** — human-in-the-loop: approve or reject the final plan
7. **NotifyTool** — fires dispatch notifications for all approved assignments
8. **AuditLogger** — writes a timestamped JSON audit record to `logs/` for every outcome

## Interactive scenario menu

On launch the app presents a numbered menu. Scenarios are loaded from `scenarios.json` — each entry has a title, one-line menu hint, detailed briefing, expected outcome, and tags.

```
╔══════════════════════════════════════════════════════╗
║  SELECT A SCENARIO                                   ║
╠══════════════════════════════════════════════════════╣
║  1  HCL Tech Park — HIGH Priority                    ║
║     SIA_DOOR · HIGH          → FULLY_STAFFED         ║
║     Conflict detection, cert expiry, buffer guard…   ║
║                                                      ║
║  2  Dmart Naini — LOW Priority Patrol                ║
║     PATROL · LOW             → FULLY_STAFFED         ║
║     Primary candidate blocked — nearest fallback…    ║
║                                                      ║
║  3  Prayagraj Railway Station — A2A Handoff          ║
║     CCTV · HIGH              → PARTIAL → A2A         ║
║     Roster too thin → DispatcherAI hands off to…     ║
║                                                      ║
║  4  Invalid Request — Pre-Agent Validation           ║
║     ARMED_RESPONSE · HIGH    → VALIDATION_FAILED     ║
║     3 hard errors caught before a single LLM token…  ║
║                                                      ║
║  5  Phoenix Mall — Cert Expiry Warning               ║
║     SIA_DOOR · MEDIUM        → FULLY_STAFFED         ║
║     Two conflicts, one cert about to expire…         ║
╠══════════════════════════════════════════════════════╣
║  A  Run all scenarios in sequence                    ║
║  Q  Quit                                             ║
╚══════════════════════════════════════════════════════╝

  Choose (1–5 / A / Q):
```

Selecting a number shows a briefing card before the agent runs:

```
╔══════════════════════════════════════════════════════╗
║  SCENARIO BRIEFING                                   ║
╠══════════════════════════════════════════════════════╣
║  HCL Tech Park — HIGH Priority                       ║
╠══════════════════════════════════════════════════════╣
║  Site     : HCL Tech Park (S001)                     ║
║  Role     : SIA_DOOR                                 ║
║  Guards   : 2 required                               ║
║  Priority : HIGH                                     ║
║  Shift    : 08:30–16:30 UTC                          ║
╠══════════════════════════════════════════════════════╣
║  What to watch:                                      ║
║  Five SIA_DOOR candidates screened one by one.       ║
║  G006 is double-booked AND has an expired cert —     ║
║  two separate hard rejects. G009 and G011 have       ║
║  certs expiring in under 21 days so the supervisor   ║
║  gets a warning but the assignment still proceeds.   ║
╠══════════════════════════════════════════════════════╣
║  HIGH priority · conflict · cert expired · buffer    ║
║  Expected : FULLY_STAFFED                            ║
╚══════════════════════════════════════════════════════╝

  Press Enter to run, or B to go back to the menu:
```

After each scenario completes you can press Enter to return to the menu or Q to quit.

## Scenarios

Scenarios are defined in `scenarios.json`. Each entry has a title, one-line menu hint, detailed "what to watch" narrative, expected outcome, and searchable tags.

| # | Site | Role | Priority | What it tests |
|---|---|---|---|---|
| 1 | HCL Tech Park | SIA_DOOR | HIGH | Conflict detection, cert expiry, buffer guard — 5 candidates screened to find 3 valid |
| 2 | Dmart Naini | PATROL | LOW | Closest guard blocked — agent falls back to next eligible candidate |
| 3 | Prayagraj Railway Station | CCTV | HIGH | Roster too thin (2 of 4 needed) → PARTIAL → A2A handoff → ReplannerAI recovery |
| 4 | Invalid request | ARMED_RESPONSE | HIGH | 3 hard errors caught by ValidateTool before any LLM token is spent |
| 5 | Phoenix Mall | SIA_DOOR | MEDIUM | CERT_EXPIRING guard assigned with supervisor warning vs CERT_EXPIRED hard reject |

## Tech stack

| Layer | Technology |
|---|---|
| Agent runtime | Microsoft Azure AI Foundry (`Azure.AI.Projects` 2.0) |
| **Foundry IQ** | Responses API + `file_search` over Foundry vector store — grounded, cited policy retrieval |
| Agent SDK | Microsoft Agents Framework 1.9 (`Microsoft.Agents.AI`) |
| LLM | Azure OpenAI `gpt-4.1-mini` via Foundry project connection |
| Runtime | .NET 10 |
| Auth | `DefaultAzureCredential` (Azure CLI / managed identity) |

## Running the demo

Follow these steps sequentially to set up the Azure cloud infrastructure, bootstrap the resources, run the application, and clean up afterwards.

### 1. Azure Infrastructure Setup
You must provision the following cloud services in your Azure subscription before running the demo:

1. **Create an Azure AI Project**: Set up a project hub in the [Azure AI Foundry Portal](https://ai.azure.com).
2. **Create Azure AI Search**: Provision an Azure AI Search service in the same region.
   - *Important*: You must select the **Basic** SKU (or higher) to support Semantic Search. The *Free* SKU does not support semantic search capabilities.
3. **Link Search Service**: In your Azure AI Studio project settings, add a **Connection** linking your Azure AI Search service to the project.
4. **Deploy AI Models**: Deploy the following model endpoints in your Azure AI Project:
   - `gpt-4.1-mini` (or your preferred project model)
   - `text-embedding-3-small` (for grounding vector search embeddings)
5. **Acquire Connection Endpoint**: Copy the Project Connection String / Project Endpoint URL from the Azure AI Studio project dashboard (e.g. `https://your-resource.services.ai.azure.com/api/projects/your-project`) and use it in step 3.

### 2. Log in and Configure Environment Variables
Make sure you are logged in to your Azure account and configure your environment variables:

```bash
az login
```

**Windows (PowerShell)**
```powershell
$env:FOUNDRY_ENDPOINT = "https://YOUR-RESOURCE.services.ai.azure.com/api/projects/YOUR-PROJECT"
$env:FOUNDRY_MODEL    = "gpt-4.1-mini"
```

**Linux / macOS (Bash)**
```bash
export FOUNDRY_ENDPOINT="https://YOUR-RESOURCE.services.ai.azure.com/api/projects/YOUR-PROJECT"
export FOUNDRY_MODEL="gpt-4.1-mini"
```

### 3. Bootstrap the Vector Store (Prerequisite)
Run the Python bootstrap script first to create the vector store, upload the knowledge base documents, and store the ID locally in `.foundry-vs-id` so the C# application can use it:

```bash
# Install required dependency
pip install azure-identity

# Run the bootstrap utility
python Tools/bootstrap_vector_store.py
```

### 4. Run the C# Application
Start the interactive C# CLI. It will automatically detect the cached vector store ID from step 3:

```bash
dotnet run
```

**Suggested demo path:**
1. Run scenario 4 (instant VALIDATION_FAILED — shows pre-agent guards, no LLM cost)
2. Run scenario 1 (full 8-step pipeline: conflict + expired cert + buffer guard)
3. Run scenario 3 (A2A handoff to ReplannerAI — the most complete reasoning trace)

### 5. Clean Up Resources (To stop billing)
When you are done testing, run the cleanup script to delete the vector store and its uploaded files from your Azure subscription to avoid daily charges:

```bash
python Tools/clean_vector_resources.py
```

For more details, see the [Vector Resource Management Guide](docs/vector_cleanup_guide.md).

## Project structure

```
DispatchAgent/
├── Agent/
│   ├── DispatchAgent.cs        # primary dispatch agent — 8-step tool pipeline
│   ├── ReplanningAgent.cs      # recovery agent — A2A input, 3 recovery strategies
│   └── AgentOrchestrator.cs    # orchestrator: validate → gates → A2A → notify → audit
├── Data/
│   └── SeedData.cs             # guards, sites, bookings, travel matrix
├── Infrastructure/
│   ├── SupervisorGate.cs       # human-in-the-loop approval gates
│   └── AuditLogger.cs          # timestamped JSON audit trail (logs/)
├── KnowledgeBase/
│   ├── site-risk-policy.md     # priority scoring and buffer guard rules
│   ├── certification-policy.md # SIA certification requirements by role
│   └── shift-fatigue-policy.md # maximum hours and fatigue thresholds
├── Models/
│   ├── DispatchRequest.cs      # inbound request record
│   ├── DispatchPlan.cs         # outbound plan record
│   ├── A2AMessage.cs           # agent-to-agent handoff envelope
│   └── ScenarioConfig.cs       # scenario menu / briefing data model
├── Tools/
│   ├── ValidateTool.cs         # pre-agent request validation
│   ├── RosterTool.cs           # get_available_guards
│   ├── RouteTool.cs            # get_travel_time
│   ├── ConflictTool.cs         # check_conflict
│   ├── PriorityTool.cs         # get_site_priority
│   ├── CertificationTool.cs    # check_certification (SIA licence validity)
│   ├── FatigueTool.cs          # check_fatigue_limit
│   ├── NotifyTool.cs           # send_dispatch_notification
│   ├── FoundryKnowledgeTool.cs # lookup_policy via Foundry IQ (Responses API)
│   └── clean_vector_resources.py # interactive cleanup utility (Python)
├── docs/
│   ├── architecture.png        # architecture diagram
│   └── vector_cleanup_guide.md # manual and Python vector cleanup instructions
├── scenarios.json              # scenario definitions with titles, briefings, tags
└── Program.cs                  # entry point — IQ probe + interactive scenario menu
```

## Agent reasoning trace — REQ-001 (FULLY_STAFFED)

```
[FoundryIQ] LIVE — policy lookups grounded via Foundry vector store

[TOOL →] validate_request(requestId=REQ-001, siteId=S001, requiredRole=SIA_DOOR, ...)
[TOOL ←] VALID

[TOOL →] lookup_policy(query="site priority staffing rules")
[TOOL ←] POLICY_GROUNDED[FoundryIQ] (sources: site-risk-policy.md):
         HIGH priority sites have risk score 100 — always assign one buffer
         guard beyond the minimum required. Critical sites: transport hubs,
         government facilities, railway stations, airports...

[TOOL →] get_site_priority(siteId=S001)
[TOOL ←] SITE:S001 PRIORITY:HIGH SCORE:100 BUFFER:1

[TOOL →] get_available_guards(requiredRole=SIA_DOOR, ...)
[TOOL ←] G001 G006 G009 G010 G011

[TOOL →] get_travel_time(G009, S001)  →  8 min   ← closest
[TOOL →] get_travel_time(G001, S001)  →  25 min
[TOOL →] get_travel_time(G011, S001)  →  28 min
[TOOL →] get_travel_time(G010, S001)  →  30 min
[TOOL →] get_travel_time(G006, S001)  →  32 min

[TOOL →] check_conflict(G006, ...)
[TOOL ←] CONFLICT: G006 booked at S004 12:30–17:30  ← rejected

[TOOL →] check_certification(G006, SIA_DOOR)
[TOOL ←] CERT_EXPIRED: G006 SIA_DOOR expired 5 days ago — REJECT

[TOOL →] check_certification(G009, SIA_DOOR)
[TOOL ←] CERT_EXPIRING: G009 expires in 3 days — WARN supervisor

[TOOL →] check_certification(G001, SIA_DOOR)
[TOOL ←] CERT_VALID: G001 valid for 365 more days

[TOOL →] check_fatigue_limit(G001)
[TOOL ←] FATIGUE_OK: G001 has worked 0.0h today

STATUS: FULLY_STAFFED  (G009 + G001 + G010 assigned)
[AUDIT] Written → logs/dispatch_REQ-001_20260607...json
```

## Agent reasoning trace — REQ-003 (A2A handoff)

```
[DispatcherAI] Only 2 CCTV guards available (G004, G007) — need 4 (3 + 1 buffer)
[DispatcherAI] STATUS: PARTIAL

[A2A] PARTIAL plan detected — handing off to ReplannerAI...
      From: DispatcherAI → To: ReplannerAI
      Type: PARTIAL_PLAN_RECOVERY_REQUEST
      Payload: { assignments: [G004, G007], shortfall: 2, ... }

[ReplannerAI] Strategy 1 — CROSS_ROLE: checking PATROL guards for CCTV coverage
[TOOL →] get_available_guards(requiredRole=PATROL, ...)
[TOOL →] check_conflict(G008, ...) → CLEAR
[TOOL →] check_certification(G008, PATROL) → CERT_VALID (PATROL can cover CCTV per policy)

[ReplannerAI] Strategy 2 — SPLIT_SHIFT: splitting 00:30–08:30 at midpoint 04:30
...

[A2A] ReplannerAI returned recovered assignments
STATUS: FULLY_STAFFED / PARTIAL (depending on availability)
```

## Console colour guide

| Colour | Meaning |
|---|---|
| Cyan | Tool call invocations `[TOOL →]`, FoundryIQ messages, menu borders |
| Yellow | Tool results, A2A handoff messages, warnings, briefing "What to watch" |
| Red | Conflicts, expired certs, validation failures |
| Green | Clear checks, confirmed assignments, FoundryIQ LIVE, FULLY_STAFFED |
| Magenta | Briefing card borders, DISPATCH BOARD summary |
