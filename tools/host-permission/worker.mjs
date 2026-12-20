// TOH-Shell Android版のホスト許可サーバー (2026-12-20)。
// GET /v1/host-permission に、ヘッダー X-Friend-Code でフレンドコードを受け取り、
// 許可リスト (シークレット ALLOWED_FRIEND_CODES、カンマか改行で区切る) にあれば {"allowed":true} を返す。
// フレンドコードは記録しない。URL にも載せない (ヘッダーで受け取る)。

const PATH = "/v1/host-permission";
const FRIEND_CODE = /^[a-z0-9]{1,32}#[0-9]{1,8}$/;

export function normalizeFriendCode(value) {
  return String(value ?? "").trim().toLowerCase();
}

export function parseAllowList(value) {
  const list = new Set();
  for (const item of String(value ?? "").split(/[\s,]+/)) {
    const code = normalizeFriendCode(item);
    if (FRIEND_CODE.test(code)) list.add(code);
  }
  return list;
}

function json(body, status = 200) {
  return new Response(JSON.stringify(body), {
    status,
    headers: {
      "content-type": "application/json; charset=utf-8",
      "cache-control": "no-store",
      "x-content-type-options": "nosniff",
    },
  });
}

export async function handleRequest(request, env) {
  const url = new URL(request.url);
  if (url.pathname !== PATH) return json({ error: "not_found" }, 404);
  if (request.method !== "GET") return json({ error: "method_not_allowed" }, 405);
  if (url.search !== "") return json({ error: "query_not_allowed" }, 400);

  const code = normalizeFriendCode(request.headers.get("x-friend-code"));
  if (!FRIEND_CODE.test(code)) return json({ allowed: false });

  return json({ allowed: parseAllowList(env.ALLOWED_FRIEND_CODES).has(code) });
}

export default {
  fetch: handleRequest,
};
