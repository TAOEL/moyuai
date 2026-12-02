import { createHmac, randomBytes, timingSafeEqual } from "node:crypto";
import { Injectable } from "@nestjs/common";
import { AppError } from "../common/errors";

const ALPHABET = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

function encodeBase32(input: Buffer): string {
  let bits = 0;
  let value = 0;
  let output = "";
  for (const byte of input) {
    value = (value << 8) | byte;
    bits += 8;
    while (bits >= 5) {
      output += ALPHABET[(value >>> (bits - 5)) & 31];
      bits -= 5;
    }
  }
  if (bits > 0) output += ALPHABET[(value << (5 - bits)) & 31];
  return output;
}

function decodeBase32(input: string): Buffer {
  const normalized = input.toUpperCase().replace(/[\s=]/g, "");
  let bits = 0;
  let value = 0;
  const output: number[] = [];
  for (const char of normalized) {
    const index = ALPHABET.indexOf(char);
    if (index < 0) throw new AppError("INVALID_ARGUMENT", "TOTP secret is not valid base32");
    value = (value << 5) | index;
    bits += 5;
    if (bits >= 8) {
      output.push((value >>> (bits - 8)) & 0xff);
      bits -= 8;
    }
  }
  return Buffer.from(output);
}

@Injectable()
export class AdminTotpService {
  generateSecret(bytes = 20): string {
    return encodeBase32(randomBytes(bytes));
  }

  code(secret: string, at: number = Date.now(), offset = 0): string {
    const counter = Math.floor(at / 1000 / 30) + offset;
    const buffer = Buffer.alloc(8);
    buffer.writeBigUInt64BE(BigInt(counter));
    const digest = createHmac("sha1", decodeBase32(secret)).update(buffer).digest();
    const offsetByte = digest[digest.length - 1] & 0x0f;
    const binary =
      ((digest[offsetByte] & 0x7f) << 24) |
      ((digest[offsetByte + 1] & 0xff) << 16) |
      ((digest[offsetByte + 2] & 0xff) << 8) |
      (digest[offsetByte + 3] & 0xff);
    return String(binary % 1_000_000).padStart(6, "0");
  }

  verify(secret: string, token: string, window = 1, at: number = Date.now()): boolean {
    if (!/^\d{6}$/.test(token)) return false;
    for (let offset = -window; offset <= window; offset += 1) {
      const expected = Buffer.from(this.code(secret, at, offset));
      const provided = Buffer.from(token);
      if (expected.length === provided.length && timingSafeEqual(expected, provided)) return true;
    }
    return false;
  }
}
