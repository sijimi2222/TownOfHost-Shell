// ゲーム内の要望(/cmd req)を Discord の要望チャンネルへ中継する。
// 受付キー・Botトークン・レート制限はバグ報告と共用し、送り先だけ DISCORD_REQUEST_* で分ける。
import { identityStorageReady, reserveIdentity } from "./request-identities.mjs";
// System.Text.Json escapes Japanese characters as six ASCII bytes each.
const maxRequestBytes = 16 * 1024;
const snowflake = /^[0-9]{17,20}$/;
const accessKeyFormat = /^[A-Za-z0-9_-]{32,128}$/;
const categories = { role: "役職の提案", feature: "機能の要望", other: "その他" };
const forumTypes = new Set([15, 16]);
const messageTypes = new Set([0, 5]);

function reply(status, body) {
    return Response.json(body, { status, headers: { "Cache-Control": "no-store" } });
}

function authHeaderMatches(request, key) {
    const supplied = request.headers.get("Authorization") ?? "";
    const expected = `Bearer ${key}`;
    if (supplied.length !== expected.length) return false;
    let difference = 0;
    for (let i = 0; i < expected.length; i++)
        difference |= supplied.charCodeAt(i) ^ expected.charCodeAt(i);
    return difference === 0;
}

async function readBody(request) {
    const reader = request.body?.getReader();
    if (!reader) return null;
    const decoder = new TextDecoder("utf-8", { fatal: true });
    let json = "";
    let size = 0;
    try {
        while (true) {
            const { done, value } = await reader.read();
            if (done) break;
            size += value.byteLength;
            if (size > maxRequestBytes) {
                await reader.cancel();
                return null;
            }
            json += decoder.decode(value, { stream: true });
        }
        const body = JSON.parse(json + decoder.decode());
        if (!body || typeof body !== "object" || Array.isArray(body)) return null;
        const allowed = ["title", "description", "version", "category", "requester", "requesterId"];
        if (Object.keys(body).some(key => !allowed.includes(key))) return null;
        const { title, description, version, category, requester, requesterId } = body;
        if (typeof title !== "string" || !title.trim() || title.length > 80 || /[\u0000-\u001F\u007F]/u.test(title)) return null;
        if (typeof description !== "string" || !description.trim() || description.length > 1700
            || /[\u0000-\u0008\u000B\u000C\u000E-\u001F\u007F]/u.test(description)) return null;
        if (typeof version !== "string" || !/^[A-Za-z0-9._+-]{1,32}$/.test(version)) return null;
        if (typeof category !== "string" || !Object.hasOwn(categories, category)) return null;
        if (typeof requester !== "string" || !requester.trim() || requester.length > 40
            || /[\u0000-\u001F\u007F]/u.test(requester)) return null;
        if (requesterId != null && (typeof requesterId !== "string" || !/^[0-9a-f]{64}$/.test(requesterId))) return null;
        return { title: title.trim(), description: description.trim(), version, category,
            requester: requester.trim(), requesterId: requesterId ?? null };
    } catch {
        return null;
    } finally {
        reader.releaseLock();
    }
}

// 名前に含まれる Discord の書式記号を無効化する(メンションは allowed_mentions で止める)
function plain(text) {
    return text.replace(/[\\`*_~|>#\[\]()-]/g, ch => `\\${ch}`);
}

function buildContent(entry, receipt) {
    return [
        `TOH-Shell v${entry.version} · ゲーム内要望（${categories[entry.category]}）`,
        `送信者：${plain(entry.requester)}`,
        `受付番号：\`${receipt}\``,
        "",
        entry.description
    ].join("\n");
}

export async function handleRequest(request, env, discordFetch = (url, options) => fetch(url, options)) {
    if (new URL(request.url).pathname !== "/v1/requests") return reply(404, { error: "not_found" });
    const checkOnly = request.method === "GET";
    if (!checkOnly && request.method !== "POST") return reply(405, { error: "method_not_allowed" });
    const channelId = env.DISCORD_REQUEST_CHANNEL_ID;
    const guildId = env.DISCORD_REQUEST_GUILD_ID;
    const tagId = env.DISCORD_REQUEST_TAG_ID || "";
    if (!snowflake.test(channelId ?? "") || !snowflake.test(guildId ?? "")
        || !snowflake.test(env.REQUEST_LOOKUP_OWNER_ID ?? "") || !env.REQUEST_IDENTITIES
        || (tagId && !snowflake.test(tagId))
        || !env.DISCORD_BOT_TOKEN || !accessKeyFormat.test(env.REPORT_ACCESS_KEY ?? "")
        || !env.REPORTS_PER_IP || !env.REPORTS_GLOBAL)
        return reply(503, { error: "not_configured" });
    const publicKey = accessKeyFormat.test(env.REPORT_PUBLIC_KEY ?? "") ? env.REPORT_PUBLIC_KEY : null;
    if (!authHeaderMatches(request, env.REPORT_ACCESS_KEY) && !(publicKey && authHeaderMatches(request, publicKey)))
        return reply(401, { error: "unauthorized" });
    if (!checkOnly && !/^application\/json(?:\s*;|$)/i.test(request.headers.get("Content-Type") ?? ""))
        return reply(415, { error: "unsupported_content_type" });
    if (Number(request.headers.get("Content-Length")) > maxRequestBytes)
        return reply(413, { error: "too_large" });

    const source = request.headers.get("CF-Connecting-IP") ?? "unknown";
    if (!(await env.REPORTS_PER_IP.limit({ key: `req:${source}` })).success
        || !(await env.REPORTS_GLOBAL.limit({ key: "requests" })).success)
        return reply(429, { error: "rate_limited" });
    const entry = checkOnly ? null : await readBody(request);
    if (!checkOnly && !entry) return reply(400, { error: "invalid_request" });

    const url = `https://discord.com/api/v10/channels/${channelId}`;
    const headers = {
        Authorization: `Bot ${env.DISCORD_BOT_TOKEN}`,
        "User-Agent": "DiscordBot (https://github.com/sijimi2222/TownOfHost-Shell, 2.2.8)"
    };
    let posting = false;
    try {
        const channelResponse = await discordFetch(url, { headers, redirect: "manual", signal: AbortSignal.timeout(6000) });
        if (!channelResponse.ok) return reply(channelResponse.status === 429 ? 429 : 503,
            { error: "channel_unavailable", upstreamStatus: channelResponse.status });
        const channel = await channelResponse.json();
        const isForum = forumTypes.has(channel.type);
        if (channel.id !== channelId || channel.guild_id !== guildId || !(isForum || messageTypes.has(channel.type)))
            return reply(503, { error: "channel_mismatch" });
        // Use an operator-selected existing tag, never a request-supplied tag.
        if (isForum && (channel.flags & 16) && !tagId)
            return reply(503, { error: "channel_tag_required" });
        if (isForum && tagId && !channel.available_tags?.some(tag => tag.id === tagId))
            return reply(503, { error: "channel_tag_mismatch" });
        if (!await identityStorageReady(env)) return reply(503, { error: "identity_storage_unavailable" });
        if (checkOnly) return reply(200, { ready: true });

        // Save first: a storage failure must not create a public post with an untraceable sender.
        const receipt = await reserveIdentity(env, entry.requesterId);
        const content = buildContent(entry, receipt);
        const message = { allowed_mentions: { parse: [], replied_user: false } };
        headers["Content-Type"] = "application/json";
        posting = true;
        if (isForum) {
            const payload = { name: entry.title, message: { ...message, content } };
            if (tagId) payload.applied_tags = [tagId];
            const result = await discordFetch(`${url}/threads`, { method: "POST", headers, redirect: "manual",
                body: JSON.stringify(payload),
                signal: AbortSignal.timeout(9000) });
            if (!result.ok) return reply(result.status === 429 ? 429 : 502,
                { error: "discord_rejected", upstreamStatus: result.status });
            const thread = await result.json();
            if (typeof thread.id !== "string" || !snowflake.test(thread.id) || thread.parent_id !== channelId)
                return reply(502, { error: "delivery_unconfirmed" });
            return reply(201, { threadId: thread.id });
        }
        const result = await discordFetch(`${url}/messages`, { method: "POST", headers, redirect: "manual",
            body: JSON.stringify({ ...message, content: `**${plain(entry.title)}**\n${content}` }),
            signal: AbortSignal.timeout(9000) });
        if (!result.ok) return reply(result.status === 429 ? 429 : 502,
            { error: "discord_rejected", upstreamStatus: result.status });
        const posted = await result.json();
        if (typeof posted.id !== "string" || !snowflake.test(posted.id) || posted.channel_id !== channelId)
            return reply(502, { error: "delivery_unconfirmed" });
        // ゲーム側は threadId を成功の印として受け取るため、メッセージIDを同じ欄で返す
        return reply(201, { threadId: posted.id });
    } catch {
        return posting
            ? reply(502, { error: "delivery_unconfirmed" })
            : reply(503, { error: "channel_connection_failed" });
    }
}
