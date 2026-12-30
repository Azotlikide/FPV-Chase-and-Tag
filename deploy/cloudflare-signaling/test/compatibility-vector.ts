import vector from "../../../tests/fixtures/signaling-v1-compatibility.json";

export interface SignalingCompatibilityVector {
  protocolVersion: number;
  accessTokenBytes: number;
  accessTokenBase64Url: string;
  maximumSignalBytes: number;
  maximumEnvelopeBytes: number;
  maximumSafeSequence: number;
  hostPeerId: string;
  clientPeerId: string;
  payloadBase64: string;
  outboundWire: string;
  inboundWire: string;
  invalidSequences: number[];
  validUtf8PeerId: string;
  invalidUtf8PeerId: string;
}

export const signalingCompatibilityVector: SignalingCompatibilityVector = vector;
