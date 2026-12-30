import { DurableObject } from "cloudflare:workers";

const protocolVersion = 1;
const minimumRoomLifetimeSeconds = 30;
const maximumRoomLifetimeSeconds = 3_600;
const minimumPeers = 2;
const maximumPeers = 8;
const maximumActiveRooms = 1_024;
const accessTokenBytes = 32;
const maximumSignalBytes = 8_192;
const maximumEnvelopeBytes = 12_288;
const maximumSafeSequence = 9_007_199_254_740_991;
const maximumOutboundBytesPerWindow = maximumEnvelopeBytes * 64;
const maximumCreationBodyBytes = 4_096;
const maximumCreationsPerWindow = 6;
const maximumActiveRoomsPerRequester = 8;
const maximumCreationEvents = maximumActiveRooms * 2;
const creationRateWindowMilliseconds = 60_000;
const signalsPerWindow = 128;
const rateWindowMilliseconds = 10_000;
const internalRequesterKeyHeader = "X-FPVCT-Requester-Key";

interface Env {
  FPVCT_SIGNALING_CREATION_KEY: string;
  FPVCT_ALLOW_INSECURE_LOOPBACK?: string;
  ROOM_DIRECTORY: DurableObjectNamespace<RoomDirectory>;
  SIGNALING_ROOMS: DurableObjectNamespace<SignalingRoom>;
}

interface CreateRoomRequest {
  peerIds: string[];
  lifetimeSeconds: number;
}

interface PeerCredential {
  peerId: string;
  accessToken: string;
}

interface RoomPeer {
  peerId: string;
  tokenHash: string;
}

interface RoomMetadata {
  version: number;
  expiresAt: number;
  peers: RoomPeer[];
}

interface DirectoryEntry {
  roomId: string;
  expiresAt: number;
  requesterKey?: string;
  createdAt?: number;
}

interface CreationEvent {
  requesterKey: string;
  createdAt: number;
}

interface SocketAttachment {
  peerId: string;
  rateWindowStart: number;
  rateCount: number;
  outboundWindowStart: number;
  outboundBytes: number;
}

interface OutboundSignal {
  version: number;
  toPeerId: string;
  sequence: number;
  payloadBase64: string;
}

const encoder = new TextEncoder();

export default {
  async fetch(request: Request, env: Env): Promise<Response> {
    const url = new URL(request.url);

    if (request.method === "GET" && url.pathname === "/healthz") {
      return jsonResponse({
        status: "ok",
        protocolVersion,
        carriesGameTraffic: false,
        requiresEndToEndPeerAuthentication: true,
      });
    }

    if (request.method === "GET" && url.pathname === "/readyz") {
      const securityReady = isConfiguredCreationKey(env.FPVCT_SIGNALING_CREATION_KEY);
      try {
        const directory = env.ROOM_DIRECTORY.getByName("directory");
        const result = await directory.fetch("https://internal/active-count");
        if (!result.ok) {
          return jsonResponse({ status: "not-ready", storageReady: false, securityReady }, 503);
        }
        const body = (await result.json()) as { activeRooms?: unknown };
        if (!Number.isInteger(body.activeRooms) || (body.activeRooms as number) < 0) {
          return jsonResponse({ status: "not-ready", storageReady: false, securityReady }, 503);
        }
        return jsonResponse({
          status: securityReady ? "ready" : "not-ready",
          protocolVersion,
          activeRooms: body.activeRooms,
          storageReady: true,
          securityReady,
        }, securityReady ? 200 : 503);
      } catch {
        return jsonResponse({ status: "not-ready", storageReady: false, securityReady }, 503);
      }
    }

    if (request.method === "POST" && url.pathname === "/v1/rooms") {
      if (!isSecureTransport(url, env)) {
        return errorResponse(400, "https-required");
      }
      if (!isConfiguredCreationKey(env.FPVCT_SIGNALING_CREATION_KEY)) {
        return errorResponse(503, "service-misconfigured");
      }
      const clientAddress = request.headers.get("CF-Connecting-IP");
      if (!isValidClientAddress(clientAddress)) {
        return errorResponse(503, "service-misconfigured");
      }
      const requesterKey = await deriveRequesterKey(clientAddress, env.FPVCT_SIGNALING_CREATION_KEY);

      let roomRequest: CreateRoomRequest;
      try {
        const body = await readBoundedText(request, maximumCreationBodyBytes);
        roomRequest = parseCreateRoomRequest(body);
      } catch {
        return errorResponse(400, "invalid-request");
      }

      const directory = env.ROOM_DIRECTORY.getByName("directory");
      return directory.fetch("https://internal/create", {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          [internalRequesterKeyHeader]: requesterKey,
        },
        body: JSON.stringify(roomRequest),
      });
    }

    if (request.method === "GET") {
      const peerRoute = parsePeerRoute(url.pathname);
      if (peerRoute !== null) {
        if (!isSecureTransport(url, env)) {
          return errorResponse(400, "https-required");
        }
        const room = env.SIGNALING_ROOMS.getByName(peerRoute.roomId);
        return room.fetch(request);
      }
    }

    return errorResponse(404, "not-found");
  },
} satisfies ExportedHandler<Env>;

export class RoomDirectory extends DurableObject<Env> {
  private creationQueue: Promise<void> = Promise.resolve();

  override async fetch(request: Request): Promise<Response> {
    const url = new URL(request.url);
    if (request.method === "GET" && url.pathname === "/active-count") {
      const entries = await this.pruneExpired(Date.now());
      return jsonResponse({ activeRooms: entries.length });
    }
    if (request.method !== "POST" || url.pathname !== "/create") {
      return errorResponse(404, "not-found");
    }

    return this.serializeCreation(() => this.createRoom(request));
  }

  private async createRoom(request: Request): Promise<Response> {
    const requesterKey = request.headers.get(internalRequesterKeyHeader);
    if (!isValidRequesterKey(requesterKey)) {
      return errorResponse(401, "unauthorized");
    }

    let roomRequest: CreateRoomRequest;
    try {
      roomRequest = parseCreateRoomRequest(await readBoundedText(request, maximumCreationBodyBytes));
    } catch {
      return errorResponse(400, "invalid-request");
    }

    const now = Date.now();
    const entries = await this.pruneExpired(now);
    const creationEvents = await this.pruneCreationEvents(now);
    if (creationEvents.length >= maximumCreationEvents) {
      return errorResponse(503, "service-capacity");
    }
    const requesterCreationEvents = creationEvents.filter((event) => event.requesterKey === requesterKey);
    if (requesterCreationEvents.length >= maximumCreationsPerWindow) {
      const retryAfter = Math.max(1, Math.ceil(
        (Math.min(...requesterCreationEvents.map((event) => event.createdAt)) +
          creationRateWindowMilliseconds - now) / 1_000,
      ));
      return rateLimitedResponse(retryAfter);
    }
    const requesterEntries = entries.filter((entry) => entry.requesterKey === requesterKey);
    if (requesterEntries.length >= maximumActiveRoomsPerRequester) {
      const retryAfter = Math.max(1, Math.ceil(
        (Math.min(...requesterEntries.map((entry) => entry.expiresAt)) - now) / 1_000,
      ));
      return rateLimitedResponse(retryAfter);
    }
    if (entries.length >= maximumActiveRooms) {
      return errorResponse(503, "service-capacity");
    }

    const expiresAt = now + roomRequest.lifetimeSeconds * 1_000;
    for (let attempt = 0; attempt < 8; attempt++) {
      const roomId = encodeBase64Url(randomBytes(16));
      if (entries.some((entry) => entry.roomId === roomId)) {
        continue;
      }

      const credentials: PeerCredential[] = [];
      const peers: RoomPeer[] = [];
      for (const peerId of roomRequest.peerIds) {
        const tokenBytes = randomBytes(accessTokenBytes);
        try {
          const accessToken = encodeBase64Url(tokenBytes);
          const tokenHash = encodeBase64Url(
            new Uint8Array(await crypto.subtle.digest("SHA-256", tokenBytes)),
          );
          credentials.push({ peerId, accessToken });
          peers.push({ peerId, tokenHash });
        } finally {
          tokenBytes.fill(0);
        }
      }

      const room = this.env.SIGNALING_ROOMS.getByName(roomId);
      const initialization = await room.fetch("https://internal/initialize", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ version: protocolVersion, expiresAt, peers } satisfies RoomMetadata),
      });
      if (initialization.status === 409) {
        continue;
      }
      if (!initialization.ok) {
        return errorResponse(503, "room-unavailable");
      }

      entries.push({ roomId, expiresAt, requesterKey, createdAt: now });
      creationEvents.push({ requesterKey, createdAt: now });
      await this.ctx.storage.put({ rooms: entries, creationEvents });
      await this.scheduleNextAlarm(expiresAt);
      return jsonResponse(
        {
          version: protocolVersion,
          roomId,
          expiresAt: new Date(expiresAt).toISOString(),
          credentials,
        },
        201,
      );
    }

    return errorResponse(503, "room-id-collision");
  }

  private async serializeCreation(action: () => Promise<Response>): Promise<Response> {
    const previous = this.creationQueue;
    let release!: () => void;
    this.creationQueue = new Promise<void>((resolve) => {
      release = resolve;
    });
    await previous;
    try {
      return await action();
    } finally {
      release();
    }
  }

  override async alarm(): Promise<void> {
    const entries = await this.pruneExpired(Date.now());
    let nextExpiry: number | undefined;
    for (const entry of entries) {
      if (nextExpiry === undefined || entry.expiresAt < nextExpiry) {
        nextExpiry = entry.expiresAt;
      }
    }
    if (nextExpiry !== undefined) {
      await this.ctx.storage.setAlarm(nextExpiry);
    }
  }

  private async pruneExpired(now: number): Promise<DirectoryEntry[]> {
    const stored = await this.ctx.storage.get<DirectoryEntry[]>("rooms") ?? [];
    if (!Array.isArray(stored) || stored.length > maximumActiveRooms || stored.some((entry) => {
      if (!isPlainObject(entry) || typeof entry.roomId !== "string" ||
          !/^[A-Za-z0-9_-]{22}$/u.test(entry.roomId) || typeof entry.expiresAt !== "number" ||
          !Number.isFinite(entry.expiresAt)) {
        return true;
      }
      if (hasExactKeys(entry, ["roomId", "expiresAt"])) {
        return false;
      }
      return !hasExactKeys(entry, ["roomId", "expiresAt", "requesterKey", "createdAt"]) ||
        !isValidRequesterKey(entry.requesterKey) || typeof entry.createdAt !== "number" ||
        !Number.isFinite(entry.createdAt) || entry.createdAt < 0 || entry.createdAt > entry.expiresAt;
    })) {
      throw new Error("invalid room directory state");
    }
    const active = stored.filter((entry) => entry.expiresAt > now);
    if (active.length !== stored.length) {
      await this.ctx.storage.put("rooms", active);
    }
    return active;
  }

  private async pruneCreationEvents(now: number): Promise<CreationEvent[]> {
    const stored = await this.ctx.storage.get<CreationEvent[]>("creationEvents") ?? [];
    if (!Array.isArray(stored) || stored.length > maximumCreationEvents || stored.some((event) =>
      !isPlainObject(event) || !hasExactKeys(event, ["requesterKey", "createdAt"]) ||
      !isValidRequesterKey(event.requesterKey) || typeof event.createdAt !== "number" ||
      !Number.isFinite(event.createdAt) || event.createdAt < 0)) {
      throw new Error("invalid room creation rate state");
    }
    const active = stored.filter((event) => event.createdAt > now - creationRateWindowMilliseconds &&
      event.createdAt <= now);
    if (active.length !== stored.length) {
      await this.ctx.storage.put("creationEvents", active);
    }
    return active;
  }

  private async scheduleNextAlarm(expiresAt: number): Promise<void> {
    const current = await this.ctx.storage.getAlarm();
    if (current === null || expiresAt < current) {
      await this.ctx.storage.setAlarm(expiresAt);
    }
  }
}

export class SignalingRoom extends DurableObject<Env> {
  override async fetch(request: Request): Promise<Response> {
    const url = new URL(request.url);
    if (request.method === "POST" && url.pathname === "/initialize") {
      if ((await this.ctx.storage.get<RoomMetadata>("metadata")) !== undefined) {
        return errorResponse(409, "room-already-initialized");
      }
      let metadata: RoomMetadata;
      try {
        metadata = parseRoomMetadata(await readBoundedText(request, maximumCreationBodyBytes));
      } catch {
        return errorResponse(400, "invalid-request");
      }
      await this.ctx.storage.put("metadata", metadata);
      await this.ctx.storage.setAlarm(metadata.expiresAt);
      return new Response(null, { status: 204 });
    }

    const route = parsePeerRoute(url.pathname);
    if (request.method !== "GET" || route === null) {
      return errorResponse(404, "not-found");
    }
    if (request.headers.get("Upgrade")?.toLowerCase() !== "websocket") {
      return errorResponse(400, "websocket-required");
    }

    const metadata = await this.ctx.storage.get<RoomMetadata>("metadata");
    if (metadata === undefined) {
      return unauthorizedResponse("room-unavailable");
    }
    if (metadata.expiresAt <= Date.now()) {
      await this.expireRoom();
      return unauthorizedResponse("room-expired");
    }

    const authorization = request.headers.get("Authorization");
    const token = parseBearerToken(authorization);
    const peer = metadata.peers.find((candidate) => candidate.peerId === route.peerId);
    let authorized = false;
    try {
      authorized = peer !== undefined && token !== null && await tokenMatches(token, peer.tokenHash);
    } finally {
      token?.fill(0);
    }
    if (!authorized) {
      return unauthorizedResponse("unauthorized");
    }
    if (this.findSocket(route.peerId) !== undefined) {
      return unauthorizedResponse("peer-already-connected");
    }

    const pair = new WebSocketPair();
    const client = pair[0];
    const server = pair[1];
    const attachment: SocketAttachment = {
      peerId: route.peerId,
      rateWindowStart: Date.now(),
      rateCount: 0,
      outboundWindowStart: Date.now(),
      outboundBytes: 0,
    };
    server.serializeAttachment(attachment);
    this.ctx.acceptWebSocket(server);
    return new Response(null, { status: 101, webSocket: client });
  }

  override async webSocketMessage(socket: WebSocket, message: string | ArrayBuffer): Promise<void> {
    try {
      await this.handleWebSocketMessage(socket, message);
    } catch {
      sendSignalingError(socket, "connection-failure");
      closeSocketBestEffort(socket, 1011, "connection-failure");
    }
  }

  private async handleWebSocketMessage(socket: WebSocket, message: string | ArrayBuffer): Promise<void> {
    const attachment = readAttachment(socket);
    if (attachment === null) {
      socket.close(1008, "unauthorized");
      return;
    }

    if (!consumeFrameBudget(socket, attachment, Date.now())) {
      sendSignalingError(socket, "rate-limited");
      closeSocketBestEffort(socket, 1008, "rate-limited");
      return;
    }

    const metadata = await this.ctx.storage.get<RoomMetadata>("metadata");
    if (metadata === undefined || metadata.expiresAt <= Date.now()) {
      sendSignalingError(socket, "room-expired");
      await this.expireRoom();
      return;
    }

    if (typeof message !== "string" || encoder.encode(message).byteLength > maximumEnvelopeBytes) {
      sendSignalingError(socket, "invalid-signal");
      return;
    }

    let signal: OutboundSignal;
    try {
      signal = parseOutboundSignal(message);
    } catch {
      sendSignalingError(socket, "invalid-signal");
      return;
    }

    if (signal.toPeerId === attachment.peerId ||
        !metadata.peers.some((peer) => peer.peerId === signal.toPeerId)) {
      sendSignalingError(socket, "target-not-authorized");
      return;
    }
    const target = this.findSocket(signal.toPeerId);
    if (target === undefined) {
      sendSignalingError(socket, "target-unavailable");
      return;
    }

    const sequenceKey = `sequence:${encodeBase64Url(encoder.encode(attachment.peerId))}:${encodeBase64Url(encoder.encode(signal.toPeerId))}`;
    const previousSequence = await this.ctx.storage.get<number>(sequenceKey);
    if (previousSequence !== undefined && signal.sequence <= previousSequence) {
      sendSignalingError(socket, "signal-replay");
      return;
    }

    const forwarded = JSON.stringify({
      type: "signal",
      version: protocolVersion,
      fromPeerId: attachment.peerId,
      sequence: signal.sequence,
      payloadBase64: signal.payloadBase64,
    });
    if (!consumeOutboundBudget(target, encoder.encode(forwarded).byteLength, Date.now())) {
      closeSocketBestEffort(target, 1008, "slow-consumer");
      sendSignalingError(socket, "target-backpressure");
      return;
    }
    try {
      target.send(forwarded);
    } catch {
      sendSignalingError(socket, "target-backpressure");
      return;
    }
    await this.ctx.storage.put(sequenceKey, signal.sequence);
  }

  override webSocketClose(socket: WebSocket, code: number, _reason: string): void {
    // Acknowledge orderly disconnects even when the runtime has already
    // replied. Never echo a peer's reason or transmit reserved status codes.
    if (code === 1000 || code === 1001) {
      closeSocketBestEffort(socket, code, "");
    }
  }

  override webSocketError(socket: WebSocket): void {
    closeSocketBestEffort(socket, 1011, "connection-error");
  }

  override async alarm(): Promise<void> {
    await this.expireRoom();
  }

  private findSocket(peerId: string): WebSocket | undefined {
    return this.ctx.getWebSockets().find((socket) => readAttachment(socket)?.peerId === peerId);
  }

  private async expireRoom(): Promise<void> {
    for (const socket of this.ctx.getWebSockets()) {
      try {
        socket.close(1000, "room-expired");
      } catch {
        // A closing socket can already be detached from the runtime.
      }
    }
    await this.ctx.storage.deleteAll();
  }
}

function parseCreateRoomRequest(text: string): CreateRoomRequest {
  const value = parseStrictObject(text, ["peerIds", "lifetimeSeconds"]);
  if (!Array.isArray(value.peerIds) ||
      value.peerIds.length < minimumPeers || value.peerIds.length > maximumPeers ||
      !value.peerIds.every((peerId) => typeof peerId === "string" && isValidPeerIdentity(peerId)) ||
      new Set(value.peerIds).size !== value.peerIds.length ||
      !Number.isInteger(value.lifetimeSeconds) ||
      (value.lifetimeSeconds as number) < minimumRoomLifetimeSeconds ||
      (value.lifetimeSeconds as number) > maximumRoomLifetimeSeconds) {
    throw new Error("invalid room request");
  }
  return {
    peerIds: value.peerIds as string[],
    lifetimeSeconds: value.lifetimeSeconds as number,
  };
}

function parseRoomMetadata(text: string): RoomMetadata {
  const value = parseStrictObject(text, ["version", "expiresAt", "peers"]);
  if (value.version !== protocolVersion || !Number.isFinite(value.expiresAt) ||
      (value.expiresAt as number) <= Date.now() || !Array.isArray(value.peers) ||
      value.peers.length < minimumPeers || value.peers.length > maximumPeers) {
    throw new Error("invalid metadata");
  }
  const peers: RoomPeer[] = value.peers.map((candidate) => {
    if (!isPlainObject(candidate) || !hasExactKeys(candidate, ["peerId", "tokenHash"]) ||
        typeof candidate.peerId !== "string" || !isValidPeerIdentity(candidate.peerId) ||
        typeof candidate.tokenHash !== "string" || decodeBase64Url(candidate.tokenHash, 32)?.byteLength !== 32) {
      throw new Error("invalid peer metadata");
    }
    return { peerId: candidate.peerId, tokenHash: candidate.tokenHash };
  });
  if (new Set(peers.map((peer) => peer.peerId)).size !== peers.length) {
    throw new Error("duplicate peer");
  }
  return { version: protocolVersion, expiresAt: value.expiresAt as number, peers };
}

function parseOutboundSignal(text: string): OutboundSignal {
  const value = parseStrictObject(text, ["version", "toPeerId", "sequence", "payloadBase64"]);
  if (value.version !== protocolVersion || typeof value.toPeerId !== "string" ||
      !isValidPeerIdentity(value.toPeerId) || !Number.isSafeInteger(value.sequence) ||
      (value.sequence as number) <= 0 || (value.sequence as number) > maximumSafeSequence ||
      typeof value.payloadBase64 !== "string") {
    throw new Error("invalid signal");
  }
  const payload = decodeSignalPayload(value.payloadBase64);
  if (payload === null || payload.byteLength === 0 || payload.byteLength > maximumSignalBytes) {
    throw new Error("invalid payload");
  }
  payload.fill(0);
  return {
    version: protocolVersion,
    toPeerId: value.toPeerId,
    sequence: value.sequence as number,
    payloadBase64: value.payloadBase64,
  };
}

function parseStrictObject(text: string, keys: readonly string[]): Record<string, unknown> {
  const value: unknown = JSON.parse(text);
  if (!isPlainObject(value) || !hasExactKeys(value, keys)) {
    throw new Error("invalid object");
  }
  return value;
}

function isPlainObject(value: unknown): value is Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value) &&
    Object.getPrototypeOf(value) === Object.prototype;
}

function hasExactKeys(value: Record<string, unknown>, expected: readonly string[]): boolean {
  const actual = Object.keys(value);
  return actual.length === expected.length && expected.every((key) => Object.hasOwn(value, key));
}

function isValidPeerIdentity(value: string): boolean {
  if (value.startsWith("str:")) {
    const identity = value.slice(4);
    const byteLength = encoder.encode(identity).byteLength;
    return byteLength >= 1 && byteLength <= 31 && !identity.includes("\0") &&
      !identity.includes("\r") && !identity.includes("\n");
  }
  if (!value.startsWith("gen:")) {
    return false;
  }
  const generic = value.slice(4);
  return generic.length >= 2 && generic.length <= 64 && generic.length % 2 === 0 &&
    /^[0-9a-fA-F]+$/.test(generic);
}

function parsePeerRoute(pathname: string): { roomId: string; peerId: string } | null {
  const segments = pathname.split("/");
  if (segments.length !== 6 || segments[1] !== "v1" || segments[2] !== "rooms" || segments[4] !== "peers") {
    return null;
  }
  try {
    const roomId = decodeURIComponent(segments[3] ?? "");
    const peerId = decodeURIComponent(segments[5] ?? "");
    if (!/^[A-Za-z0-9_-]{22}$/.test(roomId) || !isValidPeerIdentity(peerId)) {
      return null;
    }
    return { roomId, peerId };
  } catch {
    return null;
  }
}

async function readBoundedText(request: Request, maximumBytes: number): Promise<string> {
  const declaredLength = request.headers.get("Content-Length");
  if (declaredLength !== null && (!/^\d+$/.test(declaredLength) || Number(declaredLength) > maximumBytes)) {
    throw new Error("body too large");
  }
  if (request.body === null) {
    throw new Error("missing body");
  }
  const reader = request.body.getReader();
  const chunks: Uint8Array[] = [];
  let length = 0;
  try {
    while (true) {
      const result = await reader.read();
      if (result.done) {
        break;
      }
      length += result.value.byteLength;
      if (length > maximumBytes) {
        throw new Error("body too large");
      }
      chunks.push(result.value);
    }
  } finally {
    reader.releaseLock();
  }
  if (length === 0) {
    throw new Error("empty body");
  }
  const combined = new Uint8Array(length);
  let offset = 0;
  for (const chunk of chunks) {
    combined.set(chunk, offset);
    offset += chunk.byteLength;
  }
  return new TextDecoder("utf-8", { fatal: true, ignoreBOM: false }).decode(combined);
}

function randomBytes(length: number): Uint8Array {
  const bytes = new Uint8Array(length);
  crypto.getRandomValues(bytes);
  return bytes;
}

function encodeBase64Url(bytes: Uint8Array): string {
  let binary = "";
  for (const byte of bytes) {
    binary += String.fromCharCode(byte);
  }
  return btoa(binary).replaceAll("+", "-").replaceAll("/", "_").replace(/=+$/u, "");
}

function decodeBase64Url(value: string, expectedBytes: number): Uint8Array | null {
  if (!/^[A-Za-z0-9_-]+$/u.test(value) || value.length > Math.ceil(expectedBytes * 4 / 3)) {
    return null;
  }
  const normalized = value.replaceAll("-", "+").replaceAll("_", "/");
  const padded = normalized + "=".repeat((4 - normalized.length % 4) % 4);
  try {
    const binary = atob(padded);
    if (binary.length !== expectedBytes) {
      return null;
    }
    return Uint8Array.from(binary, (character) => character.charCodeAt(0));
  } catch {
    return null;
  }
}

function decodeSignalPayload(value: string): Uint8Array | null {
  if (value.length === 0 || value.length > Math.ceil(maximumSignalBytes / 3) * 4 ||
      !/^[A-Za-z0-9+/_-]+={0,2}$/u.test(value)) {
    return null;
  }
  const unpadded = value.replace(/=+$/u, "");
  if (unpadded.length % 4 === 1) {
    return null;
  }
  const normalized = unpadded.replaceAll("-", "+").replaceAll("_", "/");
  try {
    const binary = atob(normalized + "=".repeat((4 - normalized.length % 4) % 4));
    return Uint8Array.from(binary, (character) => character.charCodeAt(0));
  } catch {
    return null;
  }
}

function parseBearerToken(authorization: string | null): Uint8Array | null {
  if (authorization === null || !authorization.startsWith("Bearer ")) {
    return null;
  }
  return decodeBase64Url(authorization.slice(7), accessTokenBytes);
}

async function tokenMatches(token: Uint8Array, expectedHash: string): Promise<boolean> {
  const actualHash = new Uint8Array(await crypto.subtle.digest("SHA-256", token));
  const expected = decodeBase64Url(expectedHash, 32);
  try {
    if (expected === null) {
      return false;
    }
    let difference = actualHash.byteLength ^ expected.byteLength;
    for (let index = 0; index < actualHash.byteLength; index++) {
      difference |= actualHash[index]! ^ expected[index]!;
    }
    return difference === 0;
  } finally {
    actualHash.fill(0);
    expected?.fill(0);
  }
}

function isConfiguredCreationKey(value: string): boolean {
  const length = encoder.encode(value).byteLength;
  return length >= 32 && length <= 512;
}

function isValidClientAddress(value: string | null): value is string {
  return value !== null && value.length >= 3 && value.length <= 64 && /^[0-9A-Fa-f:.]+$/u.test(value);
}

function isValidRequesterKey(value: unknown): value is string {
  return typeof value === "string" && /^[A-Za-z0-9_-]{43}$/u.test(value);
}

async function deriveRequesterKey(clientAddress: string, secret: string): Promise<string> {
  const secretBytes = encoder.encode(secret);
  const addressBytes = encoder.encode(clientAddress);
  try {
    const key = await crypto.subtle.importKey(
      "raw",
      secretBytes,
      { name: "HMAC", hash: "SHA-256" },
      false,
      ["sign"],
    );
    return encodeBase64Url(new Uint8Array(await crypto.subtle.sign("HMAC", key, addressBytes)));
  } finally {
    secretBytes.fill(0);
    addressBytes.fill(0);
  }
}

function isSecureTransport(url: URL, env: Env): boolean {
  return url.protocol === "https:" ||
    (env.FPVCT_ALLOW_INSECURE_LOOPBACK === "true" && url.protocol === "http:" &&
      (url.hostname === "127.0.0.1" || url.hostname === "[::1]"));
}

function readAttachment(socket: WebSocket): SocketAttachment | null {
  const value: unknown = socket.deserializeAttachment();
  if (!isPlainObject(value) || !hasExactKeys(value, [
    "peerId",
    "rateWindowStart",
    "rateCount",
    "outboundWindowStart",
    "outboundBytes",
  ]) ||
      typeof value.peerId !== "string" || !isValidPeerIdentity(value.peerId) ||
      typeof value.rateWindowStart !== "number" || !Number.isFinite(value.rateWindowStart) ||
      typeof value.rateCount !== "number" || !Number.isInteger(value.rateCount) || value.rateCount < 0 ||
      typeof value.outboundWindowStart !== "number" || !Number.isFinite(value.outboundWindowStart) ||
      typeof value.outboundBytes !== "number" || !Number.isInteger(value.outboundBytes) || value.outboundBytes < 0) {
    return null;
  }
  return value as unknown as SocketAttachment;
}

function sendSignalingError(socket: WebSocket, code: string): void {
  try {
    socket.send(JSON.stringify({ type: "error", version: protocolVersion, code }));
  } catch {
    // The peer will observe the socket closure; no sensitive diagnostics are logged.
  }
}

function consumeFrameBudget(socket: WebSocket, attachment: SocketAttachment, now: number): boolean {
  if (now < attachment.rateWindowStart || now - attachment.rateWindowStart >= rateWindowMilliseconds) {
    attachment.rateWindowStart = now;
    attachment.rateCount = 0;
  }
  if (attachment.rateCount >= signalsPerWindow) {
    return false;
  }
  attachment.rateCount++;
  socket.serializeAttachment(attachment);
  return true;
}

function consumeOutboundBudget(socket: WebSocket, bytes: number, now: number): boolean {
  const attachment = readAttachment(socket);
  if (attachment === null || !Number.isInteger(bytes) || bytes < 1 || bytes > maximumEnvelopeBytes) {
    return false;
  }
  if (now < attachment.outboundWindowStart ||
      now - attachment.outboundWindowStart >= rateWindowMilliseconds) {
    attachment.outboundWindowStart = now;
    attachment.outboundBytes = 0;
  }
  if (attachment.outboundBytes + bytes > maximumOutboundBytesPerWindow) {
    return false;
  }
  attachment.outboundBytes += bytes;
  socket.serializeAttachment(attachment);
  return true;
}

function closeSocketBestEffort(socket: WebSocket, code: number, reason: string): void {
  try {
    socket.close(code, reason);
  } catch {
    // The socket may already have detached; no peer-controlled detail is logged.
  }
}

function unauthorizedResponse(code: string): Response {
  return errorResponse(401, code, {
    "WWW-Authenticate": "Bearer",
    "X-FPVCT-Error": code,
  });
}

function errorResponse(status: number, error: string, extraHeaders: Record<string, string> = {}): Response {
  return jsonResponse({ error }, status, extraHeaders);
}

function rateLimitedResponse(retryAfterSeconds: number): Response {
  return errorResponse(429, "rate-limited", {
    "Retry-After": String(Math.min(maximumRoomLifetimeSeconds, Math.max(1, retryAfterSeconds))),
  });
}

function jsonResponse(value: unknown, status = 200, extraHeaders: Record<string, string> = {}): Response {
  return new Response(JSON.stringify(value), {
    status,
    headers: {
      "Cache-Control": "no-store",
      "Content-Type": "application/json; charset=utf-8",
      "Pragma": "no-cache",
      "Referrer-Policy": "no-referrer",
      "X-Content-Type-Options": "nosniff",
      ...extraHeaders,
    },
  });
}
