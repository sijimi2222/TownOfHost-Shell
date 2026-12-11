import assert from "node:assert/strict";
import { test } from "node:test";
import { handleReport } from "./worker.mjs";
import { identityFixture } from "./identity-fixture.mjs";

const channelId = "111111111111111111";
const guildId = "222222222222222222";
const postId = "333333333333333333";
const tagId = "444444444444444444";
const key = "b".repeat(32);
const hash = "0123456789abcdef".repeat(4);
const valid = { title: "新役職の提案 @everyone", description: "能力：投票先を入れ替える\n勝利条件：生存", version: "2.2.9",
    category: "role", requester: "しじみ*", requesterId: hash };

function fixture({ type = 15, flags = 0, tags = [], allow = true, parent = channelId, env = {} } = {}) {
    const calls = [];
    const identities = identityFixture();
    const configuredEnv = {
        DISCORD_REQUEST_CHANNEL_ID: channelId, DISCORD_REQUEST_GUILD_ID: guildId,
        DISCORD_BOT_TOKEN: "test-bot-placeholder", REPORT_ACCESS_KEY: key,
        REQUEST_LOOKUP_OWNER_ID: "555555555555555555", REQUEST_IDENTITIES: identities.namespace,
        REPORTS_PER_IP: { limit: async ({ key }) => { calls.push({ limitKey: key }); return { success: allow }; } },
        REPORTS_GLOBAL: { limit: async () => ({ success: true }) },
        ...env
    };
    const route = async (body = valid, { auth = key, method = "POST", path = "/v1/requests", raw = false } = {}) => {
        const request = new Request(`https://example.invalid${path}`, {
            method,
            headers: { Authorization: `Bearer ${auth}`, "Content-Type": "application/json" },
            body: method === "GET" ? undefined : raw ? body : JSON.stringify(body)
        });
        return handleReport(request, configuredEnv, async (url, options) => {
            calls.push({ url, ...options });
            if (!options.method) return Response.json({ id: channelId, guild_id: guildId, type, flags, available_tags: tags });
            return Response.json(type === 15 ? { id: postId, parent_id: parent } : { id: postId, channel_id: parent }, { status: 201 });
        });
    };
    return { calls, route, identities };
}

test("forum: keeps hashed identity private and publishes only a random receipt", async () => {
    const { calls, route, identities } = fixture();
    const response = await route();
    assert.equal(response.status, 201);
    assert.deepEqual(await response.json(), { threadId: postId });
    const post = calls.find(c => c.method === "POST");
    assert.equal(post.url, `https://discord.com/api/v10/channels/${channelId}/threads`);
    const payload = JSON.parse(post.body);
    assert.equal(payload.name, valid.title);
    assert.deepEqual(payload.message.allowed_mentions, { parse: [], replied_user: false });
    assert.match(payload.message.content, /ゲーム内要望（役職の提案）/);
    assert.match(payload.message.content, /送信者：しじみ\\\*/);
    assert.ok(!payload.message.content.includes(hash));
    assert.ok(!payload.message.content.includes("照合ID"));
    assert.match(payload.message.content, /受付番号：`[a-f0-9]{16}`/);
    assert.equal([...identities.values.values()][0].requesterId, hash);
    assert.ok(payload.message.content.endsWith(valid.description));
    assert.equal(calls.filter(c => c.method === "POST").length, 1);
});

test("text channel: posts a single message", async () => {
    const { calls, route } = fixture({ type: 0 });
    const response = await route();
    assert.equal(response.status, 201);
    const post = calls.find(c => c.method === "POST");
    assert.equal(post.url, `https://discord.com/api/v10/channels/${channelId}/messages`);
    assert.match(JSON.parse(post.body).content, /^\*\*新役職の提案 @everyone\*\*\n/);
});

test("required-tag forum uses only an existing configured tag and readiness does not post", async () => {
    const { calls, route } = fixture({ flags: 16, tags: [{ id: tagId, name: "検討" }],
        env: { DISCORD_REQUEST_TAG_ID: tagId } });
    assert.equal((await route(null, { method: "GET" })).status, 200);
    assert.equal(calls.filter(c => c.method === "POST").length, 0);
    assert.equal((await route()).status, 201);
    const payload = JSON.parse(calls.find(c => c.method === "POST").body);
    assert.deepEqual(payload.applied_tags, [tagId]);
});

test("stale or malformed tag configuration never posts or affects text-channel messages", async () => {
    for (const id of [tagId, "not-an-id"]) {
        const { calls, route } = fixture({ flags: 16, env: { DISCORD_REQUEST_TAG_ID: id } });
        assert.equal((await route()).status, 503);
        assert.equal(calls.filter(c => c.method === "POST").length, 0);
    }
    const { calls, route } = fixture({ type: 0, env: { DISCORD_REQUEST_TAG_ID: tagId } });
    assert.equal((await route()).status, 201);
    assert.equal(JSON.parse(calls.find(c => c.method === "POST").body).applied_tags, undefined);
});

test("accepts maximum Japanese input using the game's default JSON Unicode escapes", async () => {
    const input = { ...valid, title: "題".repeat(80), description: "文".repeat(1700), requester: "名".repeat(40) };
    const raw = JSON.stringify(input).replace(/[\u0080-\uFFFF]/g,
        char => "\\u" + char.charCodeAt(0).toString(16).padStart(4, "0"));
    assert.ok(Buffer.byteLength(raw) > 8192);
    const { calls, route } = fixture();
    assert.equal((await route(raw, { raw: true })).status, 201);
    assert.ok(JSON.parse(calls.find(c => c.method === "POST").body).message.content.endsWith(input.description));
    const oversized = await route(" ".repeat(16 * 1024 + 1), { raw: true });
    assert.equal(oversized.status, 400);
    assert.equal(calls.filter(c => c.method === "POST").length, 1);
});

test("missing friend code is stored as null without public identity metadata", async () => {
    const { calls, route, identities } = fixture();
    assert.equal((await route({ ...valid, requesterId: null })).status, 201);
    assert.equal([...identities.values.values()][0].requesterId, null);
    assert.doesNotMatch(JSON.parse(calls.find(c => c.method === "POST").body).message.content, /照合ID/);
});

test("same requester gets unrelated public receipts; storage failure never creates a post", async () => {
    const { calls, route } = fixture();
    assert.equal((await route()).status, 201);
    assert.equal((await route()).status, 201);
    const contents = calls.filter(c => c.method === "POST").map(c => JSON.parse(c.body).message.content);
    assert.notEqual(contents[0].match(/受付番号：`([^`]+)`/)[1], contents[1].match(/受付番号：`([^`]+)`/)[1]);
    const broken = fixture({ env: { REQUEST_IDENTITIES: { idFromName: x => x, get: () => { throw Error("offline"); } } } });
    assert.equal((await broken.route()).status, 503);
    assert.equal(broken.calls.filter(c => c.method === "POST").length, 0);
});

test("rejects bad fields before Discord is contacted", async () => {
    for (const body of [
        { ...valid, category: "bug" },
        { ...valid, requester: "" },
        { ...valid, requester: "x".repeat(41) },
        { ...valid, requesterId: "ABC" },
        { ...valid, title: "a\nb" },
        { ...valid, description: "x".repeat(1701) },
        { ...valid, diagnostics: "0.000s round_started" },
        { ...valid, extra: 1 },
    ]) {
        const { calls, route } = fixture();
        assert.equal((await route(body)).status, 400, JSON.stringify(body).slice(0, 60));
        assert.equal(calls.filter(c => c.url).length, 0);
    }
});

test("auth, configuration and rate limits stop before Discord", async () => {
    let f = fixture();
    assert.equal((await f.route(valid, { auth: "c".repeat(32) })).status, 401);
    f = fixture({ env: { DISCORD_REQUEST_CHANNEL_ID: "" } });
    assert.equal((await f.route()).status, 503);
    f = fixture({ allow: false });
    assert.equal((await f.route()).status, 429);
    assert.ok(f.calls.some(c => c.limitKey === "req:unknown"));
    assert.equal(f.calls.filter(c => c.url).length, 0);
});

test("wrong channel, unsupported type and tag-required forums are refused without posting", async () => {
    for (const opts of [{ type: 2 }, { flags: 16 }]) {
        const { calls, route } = fixture(opts);
        assert.equal((await route()).status, 503);
        assert.equal(calls.filter(c => c.method === "POST").length, 0);
    }
    const { route } = fixture({ parent: "999999999999999999" });
    assert.equal((await route()).status, 502);
});

test("readiness check does not post, and bug reports still use their own route", async () => {
    const { calls, route } = fixture();
    const ready = await route(null, { method: "GET" });
    assert.equal(ready.status, 200);
    assert.equal(calls.filter(c => c.method === "POST").length, 0);
    assert.equal((await route(valid, { path: "/v1/other" })).status, 404);
});
