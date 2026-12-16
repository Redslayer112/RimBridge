# Security

RimBridge is a local tool. It listens on `127.0.0.1` only, requires a bearer token and never changes game state. Anything that holds the token can read the colony state; fair mode limits that to what the player can see in the game unless the player switches it off.

## Reporting a vulnerability
Use the **Report a vulnerability** button on the repository's Security tab (private advisory). Working exploits are not posted publicly.

## Scope
- Token handling
- Anything reachable from outside loopback
- Fair-mode leaks (information the player cannot see)
- File permission problems
- Anything that can write to game state
