const receiptPattern = /^[a-f0-9]{16}$/;
const hashPattern = /^[a-f0-9]{64}$/;
const snowflake = /^[0-9]{17,20}$/;
const encoder = new TextEncoder();
const reply = (status, data) => Response.json(data, { status, headers: { "Cache-Control": "no-store" } });

// A bound Durable Object has no public URL. SQLite-backed storage is configured at deployment.
export class RequestIdentityStore {
    constructor(state) { this.storage = state.storage; }
    async fetch(request) {
        const path = new URL(request.url).pathname;
        if (request.method === "GET" && path === "/ready") {
            await this.storage.get("health");
            return reply(200, { ready: true });
        }
        const receipt = path.slice(1);
        if (!receiptPattern.test(receipt)) return reply(404, { error: "not_found" });
        const key = `receipt:${receipt}`;
        if (request.method === "GET") {
            const value = await this.storage.get(key);
            return value === undefined ? reply(404, { error: "not_found" }) : reply(200, value);
        }
        if (request.method !== "PUT") return reply(405, { error: "method_not_allowed" });
        let body;
        try {
            const text = await request.text();
            if (text.length > 256) return reply(400, { error: "invalid_identity" });
            body = JSON.parse(text);
        } catch { return reply(400, { error: "invalid_identity" }); }
        if (!body || typeof body !== "object" || Array.isArray(body) || Object.keys(body).some(k => k !== "requesterId")
            || !(body.requesterId === null || typeof body.requesterId === "string" && hashPattern.test(body.requesterId)))
            return reply(400, { error: "invalid_identity" });
        const created = await this.storage.transaction(async tx => {
            if (await tx.get(key) !== undefined) return false;
            await tx.put(key, { requesterId: body.requesterId });
            return true;
        });
        return created ? reply(201, { stored: true }) : reply(409, { error: "receipt_exists" });
    }
}

function stub(env) {
    const binding = env.REQUEST_IDENTITIES;
    if (!binding || typeof binding.idFromName !== "function" || typeof binding.get !== "function")
        throw new Error("identity_storage_unavailable");
    return binding.get(binding.idFromName("request-identities-v1"));
}

export async function identityStorageReady(env) {
    return (await stub(env).fetch("https://identity.internal/ready")).ok;
}

export async function reserveIdentity(env, requesterId) {
    for (let attempt = 0; attempt < 3; attempt++) {
        const bytes = crypto.getRandomValues(new Uint8Array(8));
        const receipt = Array.from(bytes, b => b.toString(16).padStart(2, "0")).join("");
        const result = await stub(env).fetch(`https://identity.internal/${receipt}`, {
            method: "PUT", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ requesterId })
        });
        if (result.status === 201) return receipt;
        if (result.status !== 409) throw new Error("identity_storage_unavailable");
    }
    throw new Error("identity_storage_unavailable");
}

export async function handleIdentityLookup(request, env) {
    const path = new URL(request.url).pathname;
    const receipt = path.replace(/^\/v1\/request-identities\//, "");
    if (!receiptPattern.test(receipt)) return reply(404, { error: "not_found" });
    if (request.method !== "GET") return reply(405, { error: "method_not_allowed" });
    if (!env.DISCORD_BOT_TOKEN || !snowflake.test(env.REQUEST_LOOKUP_OWNER_ID ?? ""))
        return reply(503, { error: "not_configured" });
    const owner = request.headers.get("X-Shell-Owner") ?? "";
    const issued = request.headers.get("X-Shell-Time") ?? "";
    const nonce = request.headers.get("X-Shell-Nonce") ?? "";
    const signature = request.headers.get("X-Shell-Signature") ?? "";
    if (owner !== env.REQUEST_LOOKUP_OWNER_ID || !/^\d{10}$/.test(issued) || !/^[a-f0-9]{32}$/.test(nonce)
        || !hashPattern.test(signature) || Math.abs(Date.now() / 1000 - Number(issued)) > 90)
        return reply(403, { error: "forbidden" });
    const key = await crypto.subtle.importKey("raw", encoder.encode(env.DISCORD_BOT_TOKEN),
        { name: "HMAC", hash: "SHA-256" }, false, ["verify"]);
    const signed = `toh-shell-request-lookup-v1\nGET\n${path}\n${owner}\n${issued}\n${nonce}`;
    const bytes = Uint8Array.from(signature.match(/../g), value => parseInt(value, 16));
    if (!await crypto.subtle.verify("HMAC", key, bytes, encoder.encode(signed)))
        return reply(403, { error: "forbidden" });
    if (!env.REPORTS_GLOBAL || !(await env.REPORTS_GLOBAL.limit({ key: "identity-lookup-owner" })).success)
        return reply(429, { error: "rate_limited" });
    try {
        const result = await stub(env).fetch(`https://identity.internal/${receipt}`);
        if (result.status === 404) return reply(404, { error: "not_found" });
        if (!result.ok) return reply(503, { error: "identity_storage_unavailable" });
        const data = await result.json();
        return reply(200, { requesterId: data.requesterId });
    } catch { return reply(503, { error: "identity_storage_unavailable" }); }
}
