import assert from "node:assert/strict";
import { test } from "node:test";
import { handleRequest, parseAllowList } from "./worker.mjs";

const env = { ALLOWED_FRIEND_CODES: "alpha#1234, Beta#5678\ngamma#0001" };
const base = "https://example.test/v1/host-permission";

async function ask(code, { url = base, method = "GET", environment = env } = {}) {
  const headers = code === undefined ? {} : { "X-Friend-Code": code };
  const response = await handleRequest(new Request(url, { method, headers }), environment);
  return { status: response.status, body: await response.json(), cache: response.headers.get("cache-control") };
}

test("許可リストにあるフレンドコードは許可される (大文字小文字と空白を無視)", async () => {
  assert.deepEqual((await ask("alpha#1234")).body, { allowed: true });
  assert.deepEqual((await ask("  BETA#5678 ")).body, { allowed: true });
  assert.deepEqual((await ask("gamma#0001")).body, { allowed: true });
});

test("リストにないもの・形が違うもの・ヘッダーなしは不許可", async () => {
  assert.deepEqual((await ask("delta#1111")).body, { allowed: false });
  assert.deepEqual((await ask("alpha#12345x")).body, { allowed: false });
  assert.deepEqual((await ask("")).body, { allowed: false });
  assert.deepEqual((await ask(undefined)).body, { allowed: false });
});

test("許可リストが空や未設定なら誰も許可しない", async () => {
  assert.deepEqual((await ask("alpha#1234", { environment: {} })).body, { allowed: false });
  assert.deepEqual((await ask("alpha#1234", { environment: { ALLOWED_FRIEND_CODES: "" } })).body, { allowed: false });
});

test("キャッシュさせない", async () => {
  assert.equal((await ask("alpha#1234")).cache, "no-store");
});

test("ほかのパス・GET以外・URLにフレンドコードを載せた問い合わせは断る", async () => {
  assert.equal((await ask("alpha#1234", { url: "https://example.test/" })).status, 404);
  assert.equal((await ask("alpha#1234", { method: "POST" })).status, 405);
  assert.equal((await ask("alpha#1234", { url: base + "?fc=alpha%231234" })).status, 400);
});

test("リストの読み取り", () => {
  assert.deepEqual([...parseAllowList(" a#1 ,,B#2\n\nbad entry#x ")], ["a#1", "b#2"]);
});
