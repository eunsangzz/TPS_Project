const { test } = require("node:test");
const assert = require("node:assert/strict");
const { mkdtemp, rm } = require("node:fs/promises");
const os = require("node:os");
const path = require("node:path");
const { PGlite } = require("@electric-sql/pglite");
const { PlayerStore } = require("../src/player-store");
const { createApp } = require("../src/app");
const { issueUnityTokens } = require("../src/unity-auth");
const { verifySteamTicket } = require("../src/steam-auth");

test("Steam verification pins the app, service and identity and rejects invalid responses", async () => {
  const env = { STEAM_APP_ID: "123456", STEAM_PUBLISHER_KEY: "server-only" };
  const proof = "a1".repeat(32);
  const send = async (url, options) => {
    assert.equal(url.origin, "https://partner.steam-api.com");
    assert.equal(url.pathname, "/ISteamUserAuth/AuthenticateUserTicket/v1/");
    assert.equal(url.searchParams.get("appid"), env.STEAM_APP_ID);
    assert.equal(url.searchParams.get("identity"), "tps-project");
    assert.equal(url.searchParams.get("ticket"), proof);
    assert.equal(options.redirect, "error");
    assert.equal(options.headers["x-webapi-key"], env.STEAM_PUBLISHER_KEY);
    assert.ok(!url.href.includes(env.STEAM_PUBLISHER_KEY));
    return Response.json({ response: { params: { result: "OK", steamid: "76561198000000001" } } });
  };
  assert.equal(await verifySteamTicket(proof, env, send), "76561198000000001");
  for (const appid of ["", "480", "0480", "abc"]) {
    await assert.rejects(verifySteamTicket(proof, { ...env, STEAM_APP_ID: appid }, send), /not configured/);
  }
  await assert.rejects(verifySteamTicket(proof, {}, send), /not configured/);
  await assert.rejects(verifySteamTicket(proof, env, async () => new Response(null, { status: 503 })));
  for (const params of [{}, { result: "OK", steamid: "forged" }, { result: "Fail", steamid: "76561198000000001" }])
    assert.equal(await verifySteamTicket(proof, env, async () => Response.json({ response: { params } })), null);
});

test("Custom ID exchange scopes service credentials and returns only player credentials", async () => {
  const env = { UNITY_PROJECT_ID: "project", UNITY_ENVIRONMENT_ID: "env",
    UNITY_SERVICE_KEY_ID: "fixture", UNITY_SERVICE_KEY_SECRET: "fixture-secret" };
  const calls = [];
  const send = async (url, options) => {
    calls.push({ url, options });
    return Response.json(calls.length === 1 ? { accessToken: "server-only" } :
      { idToken: "player-access", sessionToken: "player-session" });
  };
  assert.deepEqual(await issueUnityTokens("steam_abc", env, send),
    { accessToken: "player-access", sessionToken: "player-session" });
  assert.equal(new URL(calls[0].url).searchParams.get("environmentId"), "env");
  assert.equal(calls[1].options.headers.Authorization, "Bearer server-only");
  assert.deepEqual(JSON.parse(calls[1].options.body), { externalId: "steam_abc" });
  await assert.rejects(issueUnityTokens("steam_abc", {}, send));
  await assert.rejects(issueUnityTokens("steam_abc", env, async () => new Response(null, { status: 403 })));
});

test("PostgreSQL-backed API", async (t) => {
  const directory = await mkdtemp(path.join(os.tmpdir(), "tps-db-test-"));
  let db;
  let server;
  let baseUrl;
  async function start() {
    db = new PGlite(directory);
    // PGlite uses the PostgreSQL engine but requires exec for multi-statement DDL.
    const adapter = { query: (sql, args) => sql.includes("CREATE TABLE") ? db.exec(sql) : db.query(sql, args) };
    const store = new PlayerStore(adapter);
    await store.initialize();
    server = createApp(store, { authLimit: 200,
      verifySteamTicket: async ticket => ticket.startsWith("ff") ? null : "7656119800000" + ticket.slice(0, 4),
      issueUnityTokens: async id => ({
      accessToken: "test-access-" + id, sessionToken: "test-session-" + id,
    }) }).listen(0, "127.0.0.1");
    await new Promise((resolve) => server.once("listening", resolve));
    baseUrl = `http://127.0.0.1:${server.address().port}`;
  }
  async function stop() {
    await new Promise((resolve) => server.close(resolve));
    await db.close();
  }
  t.after(async () => { await stop(); await rm(directory, { recursive: true, force: true }); });
  await start();
  async function request(route, { method = "GET", token, body, headers = {} } = {}) {
    const response = await fetch(baseUrl + route, {
      method,
      headers: { "Content-Type": "application/json", ...(token ? { Authorization: `Bearer ${token}` } : {}), ...headers },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    return { status: response.status, body: await response.json(), headers: response.headers };
  }
  let token;
  let second;
  let memberToken;
  let serial = 0;
  const ticket = n => String(n).padStart(4, "0") + String(++serial).padStart(60, "0");
  const steam = (proof, displayName) => request("/auth/steam", {
    method: "POST", body: { ticket: proof, displayName, steamId: "forged", userId: "user_demo" },
  });

  await t.test("legacy registration, guest, demo and web authentication are disabled", async () => {
    for (const path of ["/auth/login", "/auth/register", "/auth/guest", "/web/auth/login", "/web/auth/register"]) {
      const response = await fetch(baseUrl + path, { method: "POST", headers: { "Content-Type": "application/json" }, body: "{}" });
      assert.ok([404, 410].includes(response.status), path);
    }
    const oldHash = require("node:crypto").createHash("sha256").update("old-session").digest("hex");
    await db.query("INSERT INTO players(user_id,display_name) VALUES ('user_demo','Old')");
    await db.query("INSERT INTO sessions(token_hash,user_id,expires_at) VALUES ($1,'user_demo',NOW()+INTERVAL '1 day')", [oldHash]);
    assert.equal((await request("/auth/me", { token: "old-session" })).status, 401);
    assert.equal((await request("/multiplayer/auth", {method: "POST", token: "old-session", body: {}})).status, 401);
  });

  await t.test("only Steam proof establishes identity and a ticket cannot be replayed", async () => {
    assert.equal((await request("/ping")).body.storage, "postgresql");
    assert.deepEqual((await request("/leaderboard")).body.entries, []);
    assert.equal((await request("/scores", { method: "POST", body: { score: 10 } })).status, 401);
    assert.equal((await steam("not-hex", "Player")).status, 400);
    assert.equal((await steam("ff".repeat(32), "Player")).status, 401);
    const proof = ticket(1);
    const results = await Promise.all([steam(proof, "Player"), steam(proof, "Player")]);
    assert.deepEqual(results.map(r => r.status).sort(), [200, 401]);
    const login = results.find(r => r.status === 200);
    token = login.body.token;
    assert.match(login.body.user.id, /^steam_[a-f0-9]{32}$/);
    assert.ok(!JSON.stringify(login.body).includes("7656119800000"));
    const data = (await request("/player-data", { token })).body.playerData;
    assert.equal(data.bestScore, 0);
    assert.equal(data.coins, 100);
    for (const score of [-1, 1.5, "100", null, 2147483648]) {
      assert.equal((await request("/scores", { method: "POST", token, body: { score } })).status, 400);
    }
  });

  await t.test("higher score wins across retries, concurrent saves and profile updates", async () => {
    const saved = await request("/scores", { method: "POST", token, body: { score: 500 } });
    assert.equal(saved.body.playerData.bestScore, 500);
    const results = await Promise.all([300, 1000, 500, 1000, 0].map((score) => request("/scores", { method: "POST", token, body: { score } })));
    assert.ok(results.every((result) => result.status === 200));
    const profile = await request("/player-data", { method: "PUT", token, body: { coins: 220, level: 3, bestScore: 1, userId: "someone_else" } });
    assert.equal(profile.body.playerData.bestScore, 1000);
    assert.equal(profile.body.playerData.coins, 220);
    assert.equal(profile.body.playerData.userId, (await request("/auth/me", { token })).body.user.id);
    assert.equal((await request("/player-data", { method: "PUT", token, body: { coins: -1 } })).status, 400);
  });

  await t.test("fresh tickets resolve to the same Steam account, and profiles stay isolated", async () => {
    second = (await steam(ticket(2), "Tester")).body;
    await request("/scores", { method: "POST", token: second.token, body: { score: 2000, userId: "user_demo", runId: "d".repeat(32), skills: [{ id: "HeavyStrike", level: 2 }] } });
    const resumed = await steam(ticket(2), "Tester");
    assert.equal(resumed.body.user.id, second.user.id);
    assert.equal((await request("/player-data", { token })).body.playerData.bestScore, 1000);
    const entries = (await request("/leaderboard")).body.entries;
    assert.deepEqual(entries.map(entry => entry.bestScore), [2000, 1000]);
    assert.deepEqual(entries.map(entry => entry.rank), [1, 2]);
    assert.ok(entries.every(entry => !entry.userId && !entry.token));
    memberToken = (await steam(ticket(3), "Member")).body.token;
    await request("/scores", { method: "POST", token: memberToken, body: { score: 350 } });
  });

  await t.test("multiplayer identity and single-use room admission", async () => {
    const post = (route, token, body = {}) => request(route, { method: "POST", token, body });
    for (const credential of [second.token, memberToken]) {
      const me = await request("/auth/me", { token: credential });
      const auth = await post("/multiplayer/auth", credential, { userId: "impostor" });
      assert.equal(auth.body.accessToken, "test-access-" + me.body.user.id);
    }
    assert.equal((await post("/multiplayer/auth", "expired")).status, 401);
    assert.equal((await post("/multiplayer/tickets", null, { room: "ABC123" })).status, 401);
    const issue = async () => (await post("/multiplayer/tickets", second.token, { room: "ABC123" })).body.ticket;
    const redeem = (ticket, room = "ABC123") => post("/multiplayer/tickets/redeem", memberToken, { room, ticket });
    const first = await issue();
    const replacement = await issue();
    assert.equal((await redeem(first)).status, 403);
    assert.equal((await redeem(replacement, "DEF456")).status, 403);
    const results = await Promise.all([redeem(replacement), redeem(replacement)]);
    assert.deepEqual(results.map(r => r.status).sort(), [200, 403]);
    assert.equal(results.find(r => r.status === 200).body.userId, second.user.id);
    const expired = await issue();
    await db.query("UPDATE room_tickets SET expires_at = NOW() - INTERVAL '1 second'");
    assert.equal((await redeem(expired)).status, 403);
  });

  await t.test("scores, accounts, profile and sessions survive closing and reopening database/server", async () => {
    await stop();
    await start();
    const data = (await request("/player-data", { token })).body.playerData;
    assert.equal(data.bestScore, 1000);
    assert.equal(data.coins, 220);
    assert.equal(data.level, 3);
    assert.equal((await request("/player-data", { token: second.token })).body.playerData.bestScore, 2000);
    assert.equal((await request("/leaderboard")).body.entries[0].bestScore, 2000);
    assert.deepEqual((await request("/leaderboard")).body.entries[0].bestSkills, [{ id: "HeavyStrike", level: 2 }]);
    const login = await steam(ticket(3), "Member");
    assert.equal(login.status, 200);
    assert.equal((await request("/player-data", { token: login.body.token })).body.playerData.bestScore, 350);
  });

  await t.test("top ten is bounded, ties are deterministic and zero scores are excluded", async () => {
    for (let i = 0; i < 12; i++) {
      const account = (await steam(ticket(i + 4), "Tester " + i)).body;
      await request("/scores", { method: "POST", token: account.token, body: { score: 100 } });
    }
    const first = (await request("/leaderboard")).body.entries;
    assert.equal(first.length, 10);
    assert.deepEqual(first, (await request("/leaderboard")).body.entries);
    assert.equal(first[0].displayName, "Tester");
    assert.equal(first[9].rank, 10);
  });

  await t.test("expired session cannot read or write scores", async () => {
    await db.query("UPDATE sessions SET expires_at = NOW() - INTERVAL '1 day'");
    assert.equal((await request("/player-data", { token })).status, 401);
    assert.equal((await request("/scores", { method: "POST", token, body: { score: 9999 } })).status, 401);
    assert.equal((await request("/leaderboard")).status, 200);
  });

  await t.test("portal is served with CSP and bounded authentication requests", async () => {
    const page = await fetch(baseUrl);
    assert.equal(page.status, 200);
    assert.match(page.headers.get("content-security-policy"), /script-src 'self'/);
    const html = await page.text();
    assert.match(html, /Steam/);
    assert.doesNotMatch(html, /<form|password|회원가입/);
    const icons = await fetch(baseUrl + "/assets/lucide.js");
    assert.equal(icons.status, 200);
    await icons.arrayBuffer();
    const limitedServer = createApp({}, { authLimit: 2 }).listen(0, "127.0.0.1");
    await new Promise((resolve) => limitedServer.once("listening", resolve));
    try {
      const url = `http://127.0.0.1:${limitedServer.address().port}/auth/steam`;
      const send = () => fetch(url, { method: "POST", headers: { "Content-Type": "application/json" }, body: "{}" });
      assert.equal((await send()).status, 400);
      assert.equal((await send()).status, 400);
      const blocked = await send();
      assert.equal(blocked.status, 429);
      assert.equal((await blocked.json()).code, "RATE_LIMITED");
    } finally { await new Promise((resolve) => limitedServer.close(resolve)); }
  });
});
