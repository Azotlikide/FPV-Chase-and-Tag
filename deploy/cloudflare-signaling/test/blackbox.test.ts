import http from "node:http";
import WebSocket from "ws";
import { describe, expect, it } from "vitest";
import { signalingCompatibilityVector } from "./compatibility-vector";

const baseUrl = requiredEnvironment("FPVCT_TEST_BASE_URL");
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

describe("Cloudflare signaling black-box compatibility", () => {
  it("matches the shared .NET signaling wire vector", async () => {
    const vector = signalingCompatibilityVector;
    const response = await roomRequest({
      peerIds: [vector.hostPeerId, vector.clientPeerId],
      lifetimeSeconds: 300,
    });
    expect(response.status).toBe(201);
    const room = await response.json() as RoomResponse;
    const host = await connect(room, vector.hostPeerId);
    const client = await connect(room, vector.clientPeerId);
    const received = nextRawMessage(client);
    host.send(vector.outboundWire);
    await expect(received).resolves.toBe(vector.inboundWire);
    host.close(1000, "done");
    client.close(1000, "done");
  });

  it("reports that signaling carries no game traffic", async () => {
    const response = await fetch(`${baseUrl}/healthz`);
    expect(response.status).toBe(200);
    await expect(response.json()).resolves.toMatchObject({
      status: "ok",
      protocolVersion: 1,
      carriesGameTraffic: false,
      requiresEndToEndPeerAuthentication: true,
    });

    const readiness = await fetch(`${baseUrl}/readyz`);
    expect(readiness.status).toBe(200);
    await expect(readiness.json()).resolves.toMatchObject({
      status: "ready",
      storageReady: true,
    });
  });

  it("requires HTTPS outside explicit loopback tests and strict room input", async () => {
    const insecureStatus = await requestWithHost("localhost", "/v1/rooms", validRoomRequest(), creationHeaders());
    expect(insecureStatus).toBe(400);

    const extraField = await roomRequest({ ...validRoomRequest(), telemetry: true });
    expect(extraField.status).toBe(400);

    const duplicatePeers = await roomRequest({
      peerIds: [hostIdentity, hostIdentity],
      lifetimeSeconds: 300,
    });
    expect(duplicatePeers.status).toBe(400);
  });

  it("creates an expiring room without exposing stored token hashes", async () => {
    const response = await roomRequest(validRoomRequest());
    expect(response.status).toBe(201);
    expect(response.headers.get("Cache-Control")).toBe("no-store");
    expect(response.headers.get("Pragma")).toBe("no-cache");
    expect(response.headers.get("Referrer-Policy")).toBe("no-referrer");
    expect(response.headers.get("X-Content-Type-Options")).toBe("nosniff");
    const room = await response.json() as RoomResponse;
    expect(room.version).toBe(1);
    expect(room.roomId).toMatch(/^[A-Za-z0-9_-]{22}$/u);
    expect(new Date(room.expiresAt).getTime()).toBeGreaterThan(Date.now());
    expect(room.credentials.map((credential) => credential.peerId)).toEqual([hostIdentity, clientIdentity]);
    for (const credential of room.credentials) {
      expect(credential.accessToken).toMatch(/^[A-Za-z0-9_-]{43}$/u);
    }
    expect(JSON.stringify(room)).not.toContain("tokenHash");
  });

  it("authenticates peers and routes the compatible opaque signal envelope", async () => {
    const room = await createRoom();
    const host = await connect(room, hostIdentity);
    const client = await connect(room, clientIdentity);
    const received = nextMessage(client);
    host.send(signal(clientIdentity, 1));
    await expect(received).resolves.toEqual({
      type: "signal",
      version: 1,
      fromPeerId: hostIdentity,
      sequence: 1,
      payloadBase64: Buffer.from("opaque-gns-signal").toString("base64"),
    });
    close(host);
    close(client);
  });

  it("preserves replay protection across authenticated reconnects", async () => {
    const room = await createRoom();
    let host = await connect(room, hostIdentity);
    let client = await connect(room, clientIdentity);
    const first = nextMessage(client);
    host.send(signal(clientIdentity, 7));
    await first;
    const codes = await Promise.all([close(host), close(client)]);
    expect(codes).toEqual([1000, 1000]);

    host = await connect(room, hostIdentity);
    client = await connect(room, clientIdentity);
    const replay = nextMessage(host);
    host.send(signal(clientIdentity, 7));
    await expect(replay).resolves.toEqual({ type: "error", version: 1, code: "signal-replay" });
    close(host);
    close(client);
  });

  it("rejects a wrong bearer token and an unauthorized target", async () => {
    const room = await createRoom();
    await expect(connectWithToken(room, hostIdentity, "A".repeat(43))).rejects.toMatchObject({
      statusCode: 401,
    });

    const host = await connect(room, hostIdentity);
    const denied = nextMessage(host);
    host.send(signal("str:not-in-room", 1));
    await expect(denied).resolves.toEqual({
      type: "error",
      version: 1,
      code: "target-not-authorized",
    });
    close(host);
  });

  it("rejects binary envelopes and bounds each peer to 128 signals per window", async () => {
    const room = await createRoom();
    const host = await connect(room, hostIdentity);
    const client = await connect(room, clientIdentity);

    const invalidBinary = nextMessage(host);
    host.send(Buffer.from([1, 2, 3]));
    await expect(invalidBinary).resolves.toEqual({ type: "error", version: 1, code: "invalid-signal" });

    const rateLimited = waitForMessage(host, (message) => message.code === "rate-limited");
    for (let sequence = 1; sequence <= 129; sequence++) {
      host.send(signal(clientIdentity, sequence));
    }
    await expect(rateLimited).resolves.toEqual({ type: "error", version: 1, code: "rate-limited" });
    close(host);
    close(client);
  });
});

async function createRoom(): Promise<RoomResponse> {
  const response = await roomRequest(validRoomRequest());
  expect(response.status).toBe(201);
  return response.json() as Promise<RoomResponse>;
}

function roomRequest(body: object): Promise<Response> {
  return fetch(`${baseUrl}/v1/rooms`, {
    method: "POST",
    headers: creationHeaders(),
    body: JSON.stringify(body),
  });
}

function connect(room: RoomResponse, peerId: string): Promise<WebSocket> {
  const credential = room.credentials.find((candidate) => candidate.peerId === peerId);
  if (credential === undefined) {
    throw new Error("Missing test credential.");
  }
  return connectWithToken(room, peerId, credential.accessToken);
}

function connectWithToken(room: RoomResponse, peerId: string, token: string): Promise<WebSocket> {
  const url = new URL(baseUrl);
  url.protocol = "ws:";
  url.pathname = `/v1/rooms/${encodeURIComponent(room.roomId)}/peers/${encodeURIComponent(peerId)}`;
  return new Promise((resolve, reject) => {
    const socket = new WebSocket(url.toString(), { headers: { Authorization: `Bearer ${token}` } });
    const timeout = setTimeout(() => {
      socket.terminate();
      reject(new Error("Timed out opening a test WebSocket."));
    }, 5_000);
    socket.once("open", () => {
      clearTimeout(timeout);
      resolve(socket);
    });
    socket.once("unexpected-response", (_request, response) => {
      clearTimeout(timeout);
      response.resume();
      reject(Object.assign(new Error(`WebSocket rejected with ${response.statusCode}.`), {
        statusCode: response.statusCode,
      }));
    });
    socket.once("error", (error) => {
      clearTimeout(timeout);
      reject(error);
    });
  });
}

function validRoomRequest(): object {
  return { peerIds: [hostIdentity, clientIdentity], lifetimeSeconds: 300 };
}

function creationHeaders(): Record<string, string> {
  const clientAddress = `198.51.100.${requesterAddressCounter}`;
  requesterAddressCounter++;
  return {
    "Content-Type": "application/json",
    "CF-Connecting-IP": clientAddress,
  };
}

function signal(toPeerId: string, sequence: number): string {
  return JSON.stringify({
    version: 1,
    toPeerId,
    sequence,
    payloadBase64: Buffer.from("opaque-gns-signal").toString("base64"),
  });
}

function nextMessage(socket: WebSocket): Promise<Record<string, unknown>> {
  return waitForMessage(socket, () => true);
}

function nextRawMessage(socket: WebSocket): Promise<string> {
  return new Promise((resolve, reject) => {
    const timeout = setTimeout(() => reject(new Error("Timed out waiting for a raw WebSocket message.")), 5_000);
    socket.once("message", (data, isBinary) => {
      clearTimeout(timeout);
      if (isBinary) {
        reject(new Error("Expected a text WebSocket message."));
        return;
      }
      resolve(data.toString());
    });
  });
}

function waitForMessage(
  socket: WebSocket,
  predicate: (message: Record<string, unknown>) => boolean,
): Promise<Record<string, unknown>> {
  return new Promise((resolve, reject) => {
    const timeout = setTimeout(() => {
      socket.off("message", onMessage);
      reject(new Error("Timed out waiting for a WebSocket message."));
    }, 5_000);
    const onMessage = (data: WebSocket.RawData, isBinary: boolean) => {
      if (isBinary) {
        return;
      }
      const message = JSON.parse(data.toString()) as Record<string, unknown>;
      if (!predicate(message)) {
        return;
      }
      clearTimeout(timeout);
      socket.off("message", onMessage);
      resolve(message);
    };
    socket.on("message", onMessage);
  });
}

function close(socket: WebSocket): Promise<number> {
  if (socket.readyState === WebSocket.CLOSED) {
    return Promise.resolve(1006);
  }
  return new Promise((resolve) => {
    const timeout = setTimeout(() => {
      socket.terminate();
      resolve(1006);
    }, 2_000);
    socket.once("close", (code) => {
      clearTimeout(timeout);
      resolve(code);
    });
    socket.close(1000, "done");
  });
}

function requestWithHost(host: string, path: string, body: object, headers: Record<string, string>): Promise<number> {
  const endpoint = new URL(baseUrl);
  return new Promise((resolve, reject) => {
    const request = http.request({
      hostname: endpoint.hostname,
      port: endpoint.port,
      method: "POST",
      path,
      headers: { ...headers, Host: `${host}:${endpoint.port}` },
    }, (response) => {
      response.resume();
      response.once("end", () => resolve(response.statusCode ?? 0));
    });
    request.once("error", reject);
    request.end(JSON.stringify(body));
  });
}

function requiredEnvironment(name: string): string {
  const value = process.env[name];
  if (value === undefined || value.length === 0) {
    throw new Error(`Missing ${name}.`);
  }
  return value;
}
