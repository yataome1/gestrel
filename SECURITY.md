# Security policy

Gestrel installs global keyboard and mouse hooks, so we treat security reports with priority.

## Supported versions

| Version | Supported |
| --- | --- |
| Latest 0.9.x / 1.x | Yes |
| Older | No |

## Reporting a vulnerability

Use GitHub **private vulnerability reporting** (Security → Report a vulnerability). Don't open a public issue.

- We acknowledge within 3 working days and give an initial assessment within 10.
- Fixes for confirmed issues ship in a patch release; credit is given unless you prefer otherwise.

## Scope notes

- External commands (`command` actions) run whatever the configuration says, by design. Importing a configuration always lists every command line for confirmation first (FR-33), and commands never run elevated.
- Gestrel has no network code. Any network activity attributable to Gestrel is a vulnerability.
