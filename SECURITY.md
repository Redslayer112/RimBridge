# Security

RimBridge is a local tool: it listens on `127.0.0.1` only, requires a bearer token, and never changes game state.
Anything that holds your token can read your colony state (fair mode limits that to what you can see in-game unless you turn it off).

**Report a vulnerability** privately through GitHub's "Report a vulnerability" button on the repository's Security tab (or open an issue without exploit details and ask for a private channel). Please do not post working exploits publicly.

In scope: token handling, anything reachable from outside loopback, fair-mode leaks (information the player cannot see), file permission problems, anything that could write to game state.
