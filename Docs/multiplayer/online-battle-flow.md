# Online Battle Mode

The current implementation uses dedicated servers: see [dedicated-server.md](dedicated-server.md). Relay/Edgegap probes and player-hosted room publication were removed.

Movement prediction and its current limits: see [prediction-and-reconciliation.md](prediction-and-reconciliation.md).

A spectator joining a live Battle arena receives the current destructible map, active network objects, eliminated player identities, and the latest timer and pause state. Eliminated identities remain observed so a Revenge return can reactivate the player. Spectators present server state without submitting gameplay input.

Any participant can pause or resume with Start. The room owner retains navigation of the pause menu and its scene actions.

The network slot is independent of the local character preference. The server seeds each human cursor from the connection's personal P1 selection when that character and palette are available. A confirmed selection updates that person's preference for the next selection.

Public and room chat, keyboard controls and protocol 63 deployment: see [online-chat.md](online-chat.md).
