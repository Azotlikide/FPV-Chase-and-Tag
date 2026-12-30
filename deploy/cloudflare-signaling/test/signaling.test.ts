import { evictAllDurableObjects, SELF } from "cloudflare:test";
import { describe, expect, it } from "vitest";
import { signalingCompatibilityVector } from "./compatibility-vector";

const hostIdentity = "str:host-cloudflare-test";
const clientIdentity = "str:client-cloudflare-test";
let requesterAddressCounter = 1;

interface Credential {
  peerId: string;
  accessToken: string;
}

interface RoomResponse {
  version: number;
  roomId: string;
  expiresAt: string;
  credentials: Credential[];
}

describe("Cloudflare signaling compatibility", () => {
  it("matches the shared .NET signaling wire vector exactly", async () => {
    const vector = signalingCompatibilityVector;
    expect(vector.protocolVersion).toBe(1);
    expect(vector.accessTokenBytes).toBe(32);
    expect(vector.accessTokenBase64Url).toHaveLength(43);
    expect(vector.maximumSignalBytes).toBe(8_192);
    expect(vector.maximumEnvelopeBytes).toBe(12_288);
    expect(vector.maximumSafeSequence).toBe(Number.MAX_SAFE_INTEGER);

    const response = await roomRequest({
      peerIds: [vector.hostPeerId, vector.clientPeerId],
      lifetimeSeconds: 300,
    });
    expect(response.status).toBe(201);
    const room = await response.json<RoomResponse>();
    const host = await connect(room, vector.hostPeerId);
    const client = await connect(room, vector.clientPeerId);
    const received = nextRawMessage(client);
    host.send(vector.outboundWire);
    await expect(received).resolves.toBe(vector.inboundWire);
    host.close(1000, "done");
    client.close(1000, "done");
  });

  it("reports that signaling carries no game traffic", async () => {
    const response = await workerFetch("https://example.test/healthz");
    expect(response.status).toBe(200);
    await expect(response.json()).resolves.toMatchObject({
      status: "ok",
      protocolVersion: 1,
      carriesGameTraffic: false,
      requiresEndToEndPeerAuthentication: true,
    });

    const readiness = await workerFetch("https://example.test/readyz");
    expect(readiness.status).toBe(200);
    await expect(readiness.json()).resolves.toMatchObject({
      status: "ready",
      storageReady: true,
    });
  });

  it("requires an edge-supplied client address and rejects malformed rooms", async () => {
    const insecure = await workerFetch("http://example.test/v1/rooms", {
      method: "POST",
      headers: creationHeaders(),
      body: JSON.stringify(validRoomRequest()),
    });
    expect(insecure.status).toBe(400);

    const missingAddress = await workerFetch("https://example.test/v1/rooms", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(validRoomRequest()),
    });
    expect(missingAddress.status).toBe(503);

    const malformedAddress = await workerFetch("https://example.test/v1/rooms", {
      method: "POST",
      headers: creationHeaders("not-an-ip"),
      body: JSON.stringify(validRoomRequest()),
    });
    expect(malformedAddress.status).toBe(503);

    const extraField = await workerFetch("https://example.test/v1/rooms", {
      method: "POST",
      headers: creationHeaders(),
      body: JSON.stringify({ ...validRoomRequest(), telemetry: true }),
    });
    expect(extraField.status).toBe(400);

    const duplicatePeers = await workerFetch("https://example.test/v1/rooms", {
      method: "POST",
      headers: creationHeaders(),
      body: JSON.stringify({ peerIds: [hostIdentity, hostIdentity], lifetimeSeconds: 300 }),
    });
    expect(duplicatePeers.status).toBe(400);
  });

  it("creates an expiring room without returning stored token hashes", async () => {
    const response = await roomRequest(validRoomRequest());
    expect(response.status).toBe(201);
    expect(response.headers.get("Cache-Control")).toBe("no-store");
    expect(response.headers.get("Pragma")).toBe("no-cache");
    expect(response.headers.get("Referrer-Policy")).toBe("no-referrer");
    expect(response.headers.get("X-Content-Type-Options")).toBe("nosniff");
    const room = await response.json<RoomResponse>();
    expect(room.version).toBe(1);
    expect(room.roomId).toMatch(/^[A-Za-z0-9_-]{22}$/u);
    expect(new Date(room.expiresAt).getTime()).toBeGreaterThan(Date.now());
    expect(room.credentials.map((credential) => credential.peerId)).toEqual([hostIdentity, clientIdentity]);
    for (const credential of room.credentials) {
      expect(credential.accessToken).toMatch(/^[A-Za-z0-9_-]{43}$/u);
    }
    expect(JSON.stringify(room)).not.toContain("tokenHash");
  });

  it("authenticates peers and routes only the compatible opaque signal envelope", async () => {
    const room = await createRoom();
    const host = await connect(room, hostIdentity);
    const client = await connect(room, clientIdentity);
    const received = nextMessage(client);
    host.send(JSON.stringify({
      version: 1,
      toPeerId: clientIdentity,
      sequence: 1,
      payloadBase64: btoa("opaque-gns-signal"),
    }));

    await expect(received).resolves.toEqual({
      type: "signal",
      version: 1,
      fromPeerId: hostIdentity,
      sequence: 1,
      payloadBase64: btoa("opaque-gns-signal"),
    });
    host.close(1000, "done");
    client.close(1000, "done");
  });

  it("preserves replay protection across Durable Object hibernation", async () => {
    const room = await createRoom();
    const host = await connect(room, hostIdentity);
    const client = await connect(room, clientIdentity);
    const first = nextMessage(client);
    host.send(signal(clientIdentity, 7));
    await first;

    await evictAllDurableObjects();
    const replay = nextMessage(host);
    host.send(signal(clientIdentity, 7));
    await expect(replay).resolves.toEqual({ type: "error", version: 1, code: "signal-replay" });
    host.close(1000, "done");
    client.close(1000, "done");
  });

  it("rejects a wrong bearer token and an unauthorized target", async () => {
    const room = await createRoom();
    const wrongToken = await workerFetch(peerUrl(room.roomId, hostIdentity), {
      headers: {
        Authorization: "Bearer AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA",
        Upgrade: "websocket",
      },
    });
    expect(wrongToken.status).toBe(401);
    expect(wrongToken.headers.get("X-FPVCT-Error")).toBe("unauthorized");

    for (const malformedToken of ["A".repeat(42), "A".repeat(44)]) {
      const malformed = await workerFetch(peerUrl(room.roomId, hostIdentity), {
        headers: {
          Authorization: `Bearer ${malformedToken}`,
          Upgrade: "websocket",
        },
      });
      expect(malformed.status).toBe(401);
    }

    const host = await connect(room, hostIdentity);
    const denied = nextMessage(host);
    host.send(signal("str:not-in-room", 1));
    await expect(denied).resolves.toEqual({
      type: "error",
      version: 1,
      code: "target-not-authorized",
    });

    const unsafeSequence = nextMessage(host);
    host.send(signal(clientIdentity, Number.MAX_SAFE_INTEGER + 1));
    await expect(unsafeSequence).resolves.toEqual({
      type: "error",
      version: 1,
      code: "invalid-signal",
    });
    host.close(1000, "done");
  });

  it("rejects binary envelopes and bounds each peer to 128 signals per window", async () => {
    const room = await createRoom();
    const host = await connect(room, hostIdentity);
    const client = await connect(room, clientIdentity);

    const invalidBinary = nextMessage(host);
    host.send(new Uint8Array([1, 2, 3]).buffer);
    await expect(invalidBinary).resolves.toEqual({ type: "error", version: 1, code: "invalid-signal" });

    const rateLimited = nextMessage(host);
    for (let sequence = 1; sequence <= 129; sequence++) {
      host.send(signal(clientIdentity, sequence));
    }
    await expect(rateLimited).resolves.toEqual({ type: "error", version: 1, code: "rate-limited" });
    host.close(1000, "done");
    client.close(1000, "done");
  });

  it("strictly limits public room creation without leaking the requester or server secret", async () => {
    const clientAddress = "203.0.113.77";
    for (let index = 0; index < 6; index++) {
      const response = await roomRequest(validRoomRequest(), clientAddress);
      expect(response.status).toBe(201);
    }
    const limited = await roomRequest(validRoomRequest(), clientAddress);
    expect(limited.status).toBe(429);
    expect(limited.headers.get("Retry-After")).toBe("60");
    const responseText = await limited.text();
    expect(responseText).toBe('{"error":"rate-limited"}');
    expect(responseText).not.toContain(clientAddress);
    expect(responseText).not.toContain("test-only-creation-key");
  });
});

async function createRoom(): Promise<RoomResponse> {
  const response = await roomRequest(validRoomRequest());
  expect(response.status).toBe(201);
  return response.json<RoomResponse>();
}

function roomRequest(body: object, clientAddress = nextRequesterAddress()): Promise<Response> {
  return workerFetch("https://example.test/v1/rooms", {
    method: "POST",
    headers: creationHeaders(clientAddress),
    body: JSON.stringify(body),
  });
}

async function connect(room: RoomResponse, peerId: string): Promise<WebSocket> {
  const credential = room.credentials.find((candidate) => candidate.peerId === peerId);
  if (credential === undefined) {
    throw new Error("Missing test credential.");
  }
  const response = await workerFetch(peerUrl(room.roomId, peerId), {
    headers: {
      Authorization: `Bearer ${credential.accessToken}`,
      Upgrade: "websocket",
    },
  });
  expect(response.status).toBe(101);
  const socket = response.webSocket;
  if (socket === null) {
    throw new Error("Missing WebSocket response.");
  }
  socket.accept();
  return socket;
}

function workerFetch(input: string, init?: RequestInit): Promise<Response> {
  return SELF.fetch(input, init);
}

function validRoomRequest(): object {
  return { peerIds: [hostIdentity, clientIdentity], lifetimeSeconds: 300 };
}

function creationHeaders(clientAddress = nextRequesterAddress()): Record<string, string> {
  return {
    "Content-Type": "application/json",
    "CF-Connecting-IP": clientAddress,
  };
}

function nextRequesterAddress(): string {
  const address = `198.51.100.${requesterAddressCounter}`;
  requesterAddressCounter++;
  return address;
}

function peerUrl(roomId: string, peerId: string): string {
  return `https://example.test/v1/rooms/${encodeURIComponent(roomId)}/peers/${encodeURIComponent(peerId)}`;
}

function signal(toPeerId: string, sequence: number): string {
  return JSON.stringify({
    version: 1,
    toPeerId,
    sequence,
    payloadBase64: btoa("opaque-gns-signal"),
  });
}

function nextMessage(socket: WebSocket): Promise<unknown> {
  return new Promise((resolve, reject) => {
    const timeout = setTimeout(() => reject(new Error("Timed out waiting for WebSocket message.")), 5_000);
    socket.addEventListener("message", (event) => {
      clearTimeout(timeout);
      resolve(JSON.parse(event.data as string) as unknown);
    }, { once: true });
  });
}

function nextRawMessage(socket: WebSocket): Promise<string> {
  return new Promise((resolve, reject) => {
    const timeout = setTimeout(() => reject(new Error("Timed out waiting for raw WebSocket message.")), 5_000);
    socket.addEventListener("message", (event) => {
      clearTimeout(timeout);
      resolve(event.data as string);
    }, { once: true });
  });
}
