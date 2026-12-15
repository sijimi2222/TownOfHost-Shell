import assert from "node:assert/strict";
import { createHmac } from "node:crypto";
import { test } from "node:test";
import { handleReport } from "./worker.mjs";
import { identityFixture } from "./identity-fixture.mjs";

const owner = "555555555555555555";
const token = "test-bot-placeholder";
const receipt = "0123456789abcdef";
const hash = "ab".repeat(32);
const path = `/v1/request-identities/${receipt}`;
function signed({ who = owner, time = Math.floor(Date.now() / 1000).toString(), secret = token, target = path } = {}) {
    const nonce = "ab".repeat(16);
    const data = `toh-shell-request-lookup-v1\nGET\n${target}\n${who}\n${time}\n${nonce}`;
    return { "X-Shell-Owner": who, "X-Shell-Time": time, "X-Shell-Nonce": nonce,
        "X-Shell-Signature": createHmac("sha256", secret).update(data).digest("hex") };
}
function env(namespace) {
    return { DISCORD_BOT_TOKEN: token, REQUEST_LOOKUP_OWNER_ID: owner, REQUEST_IDENTITIES: namespace,
        REPORTS_GLOBAL: { limit: async () => ({ success: true }) } };
}

test("only owner-signed lookup can retrieve a stored hash; public intake keys cannot", async () => {
    const store = identityFixture();
    await store.object.fetch(new Request(`https://identity.internal/${receipt}`, {
        method: "PUT", body: JSON.stringify({ requesterId: hash }) }));
    const configured = env(store.namespace);
    for (const headers of [{}, { Authorization: "Bearer " + "a".repeat(32) }, signed({ who: "666666666666666666" }),
        signed({ secret: "wrong-token" }), signed({ time: "1000000000" }), signed({ target: path + "00" })]) {
        const response = await handleReport(new Request("https://relay.invalid" + path, { headers }), configured);
        assert.equal(response.status, 403);
        assert.ok(!(await response.text()).includes(hash));
    }
    const response = await handleReport(new Request("https://relay.invalid" + path, { headers: signed() }), configured);
    assert.equal(response.status, 200);
    assert.equal(response.headers.get("Cache-Control"), "no-store");
    assert.deepEqual(await response.json(), { requesterId: hash });
});

test("storage accepts hash/null only, does not overwrite receipts, and distinguishes missing entries", async () => {
    const store = identityFixture();
    for (const value of [{ requesterId: "friend#1234" }, { requesterId: hash, name: "private" }]) {
        assert.equal((await store.object.fetch(new Request(`https://internal/${receipt}`, {
            method: "PUT", body: JSON.stringify(value) }))).status, 400);
    }
    const request = () => new Request(`https://internal/${receipt}`, { method: "PUT", body: '{"requesterId":null}' });
    assert.equal((await store.object.fetch(request())).status, 201);
    assert.equal((await store.object.fetch(request())).status, 409);
    const response = await handleReport(new Request("https://relay.invalid" + path, { headers: signed() }), env(store.namespace));
    assert.deepEqual(await response.json(), { requesterId: null });
    const missing = "/v1/request-identities/ffffffffffffffff";
    assert.equal((await handleReport(new Request("https://relay.invalid" + missing,
        { headers: signed({ target: missing }) }), env(store.namespace))).status, 404);
});
