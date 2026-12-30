# Room service operations

The existing service helps pilots find each other. The host keeps scoring and gameplay on the peer connection. A green package test with an example origin says nothing about the live service.

## Before serving a release

1. Confirm the deployment account against the local account pin, then record the currently active Worker version and its rollback target privately. Review **Workers & Pages** and **Durable Objects** usage and billing for that same account. Keep origins, credentials and room data out of the report.
2. Compare the deployed revision with the [Worker configuration](../deploy/cloudflare-signaling/wrangler.jsonc). Review the two SQLite-backed classes, migrations and server-side creation key. Test the [locked project and dry-run bundle](../deploy/cloudflare-signaling/README.md) without changing the live Worker.
3. Use the [read-only readiness check](../tools/assert-signaling-ready.ps1) with the reviewed HTTPS origin. A healthy protocol 1 service must also report ready storage, configured security and remaining capacity. A missing readiness route requires investigation of the deployment or routing. Do not substitute the liveness response.
4. If a change is necessary, obtain explicit authorization before using the [deployment procedure](../deploy/cloudflare-signaling/README.md). Do not rotate credentials, create another service or change the plan during verification. After an authorized change, recheck both routes before setting `PUBLIC_SIGNALING_ENDPOINT`. The origin will be visible in the Windows ZIP.

## Capacity and cost

These are provider reference figures checked on 30 December 2026. They describe plan limits, not the account's current subscription, usage or remaining allowance.

| Resource | Reference allowance on Free |
| --- | --- |
| [Worker requests and CPU](https://developers.cloudflare.com/workers/platform/pricing/) | 100,000 requests per day and 10 ms of CPU per invocation |
| [Durable Objects compute](https://developers.cloudflare.com/durable-objects/platform/pricing/) | 100,000 requests and 13,000 GB-seconds per day |
| [SQLite storage operations](https://developers.cloudflare.com/durable-objects/platform/pricing/) | 5 million rows read and 100,000 rows written per day |

Workers Paid starts at USD 5 per account per month. Usage above the applicable allowances can add cost. Confirm the price, existing shared workloads and budget before changing plans. No paid upgrade is part of release preparation.

The [room limits](signaling-service.md#room-limits) cap simultaneous state and creation rates. They cannot predict a number of matches per day. One room can involve multiple HTTP requests, WebSocket messages, Durable Object calls, alarms and storage operations. Inspect peak and daily consumption separately.

## If readiness fails

Hold the release. Distinguish missing routes, invalid configuration, unavailable storage and exhausted quotas. Keep logging limited to redacted outcomes. Avoid repeated room creation. During an incident, post a short status in the support channel only with authorization. For a regression, review compatibility of stored state and migrations before an authorized rollback to the recorded version. Recheck both routes and record the outcome. A successful probe does not establish real gameplay.
