# Shift & Fatigue Policy

## Maximum Working Hours

| Rule | Limit |
|---|---|
| Maximum daily hours per guard | 10 hours |
| Maximum consecutive shift hours | 12 hours (with supervisor override only) |
| Minimum rest period between shifts | 8 hours |

## Fatigue Status

| Status | Condition | Action |
|---|---|---|
| FATIGUE_OK | Guard has worked fewer than 10 hours today | May be assigned |
| FATIGUE_LIMIT_REACHED | Guard has worked 10 or more hours today | Must not be assigned — hard rejection |

## Leave and Availability

- Guards on approved leave are excluded from the available roster automatically.
- A guard whose leave ends before the shift start time may be flagged as a VOLUNTEER in recovery scenarios.
- Volunteer flagging requires supervisor override — it is never an automatic assignment.

## Split Shift Rules

Split shifts may be used in recovery (PARTIAL plan) scenarios only:
- A shift may be divided at the midpoint into two equal halves.
- Each half must be covered by a different conflict-free guard.
- Both guards must individually pass the fatigue check for their assigned window.
- Split shift plans must be noted in the audit record.

## Overtime Policy

Shifts that would cause a guard to exceed 10 daily hours are blocked at dispatch time.
Supervisor override is required to proceed and is logged in the audit trail.
