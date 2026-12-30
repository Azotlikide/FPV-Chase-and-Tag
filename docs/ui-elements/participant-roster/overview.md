# Participant roster — overview

## Purpose

The participant roster is the central list in the main window. It shows who occupies the private match, the host, the local participant, each selected drone, readiness or current role, and host-relative connection quality.

## Ordering and capacity

The room supports a minimum configured capacity of two and a maximum of eight participants. The host remains first; the other occupied slots follow the session's stable participant order. This lobby list is not the final-result ranking: it does not sort participants by run time.

The section header reports the occupied count against the configured capacity. Occupied participants receive full rows. If at least one place is still free, one waiting placeholder summarizes that vacancy; the UI does not draw an unlimited set of empty rows. The list scrolls when all rows cannot fit, notably at higher player counts.

## What each row communicates

Every occupied row may show an avatar, host crown, display name, local `You` marker, drone thumbnail and name, readiness or role text, and a compact latency indicator. See the separate Participant row and Latency indicator specifications for their precise behavior.

## Empty and maximum cases

With only the host present, the host row and a waiting state make the room's incompleteness clear. At eight participants, all identities remain reachable through scrolling without enlarging the fixed main window. Long names or drone labels are shortened inside their columns rather than changing the list geometry.
