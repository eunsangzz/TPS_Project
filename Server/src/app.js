const express = require("express");
const path = require("node:path");
const helmet = require("helmet");
const { rateLimit } = require("express-rate-limit");
const { parseScoreSkills } = require("./score-skills");

function validName(value) {
  return typeof value === "string" && value.trim().length >= 1 && value.trim().length <= 32 && !/[<>\x00-\x1f\x7f]/.test(value);
}

function isInteger(value, minimum = 0) {
  return Number.isInteger(value) && value >= minimum && value <= 2147483647;
}

function createApp(store, { authLimit = 30, verifySteamTicket = require("./steam-auth").verifySteamTicket,
  issueUnityTokens = require("./unity-auth").issueUnityTokens } = {}) {
  const app = express();
  app.disable("x-powered-by");
  app.set("trust proxy", 1);
  app.use(helmet({ contentSecurityPolicy: { directives: { "upgrade-insecure-requests": null } } }));
  app.use(express.json({ limit: "8kb" }));
  app.use((req, res, next) => { res.set("Cache-Control", "no-store"); next(); });
  const authLimiter = rateLimit({ windowMs: 15 * 60 * 1000, limit: authLimit,
    standardHeaders: "draft-7", legacyHeaders: false,
    message: { error: "too many authentication attempts", code: "RATE_LIMITED" } });
  async function requireAuth(req, res, next) {
    const header = req.get("Authorization") || "";
    const token = header.startsWith("Bearer ") ? header.slice(7) : "";
    req.user = token && token.length <= 256 ? await store.authenticate(token) : null;
    if (!req.user) return res.status(401).json({ error: "invalid or expired token" });
    next();
  }

  app.get("/ping", async (req, res) => {
    await store.db.query("SELECT 1");
    res.json({ message: "pong", storage: "postgresql", serverTime: new Date().toISOString() });
  });
  app.post("/auth/steam", authLimiter, async (req, res) => {
    const { ticket, displayName } = req.body || {};
    if (typeof ticket !== "string" || !/^(?:[0-9a-fA-F]{2}){16,2560}$/.test(ticket))
      return res.status(400).json({ error: "invalid Steam ticket format" });
    const proof = ticket.toLowerCase();
    const steamId = await verifySteamTicket(proof);
    if (!steamId) return res.status(401).json({ error: "Steam verification failed" });
    // The nickname is untrusted display text. Only Valve determines identity.
    const session = await store.createSteamSession(steamId, validName(displayName) ? displayName.trim() : "Steam Player", proof);
    if (!session) return res.status(401).json({ error: "Steam ticket already used" });
    res.json(session);
  });
  app.get("/auth/me", requireAuth, (req, res) => {
    res.json({ user: req.user });
  });
  app.post("/multiplayer/auth", requireAuth, authLimiter, async (req, res) => {
    try {
      res.json(await issueUnityTokens(req.user.id));
    } catch {
      res.status(503).json({ error: "multiplayer authentication unavailable" });
    }
  });
  app.post("/multiplayer/tickets", requireAuth, authLimiter, async (req, res) => {
    const room = req.body?.room;
    if (typeof room !== "string" || !/^[A-Z0-9]{1,16}$/.test(room)) return res.sendStatus(400);
    res.json({ ticket: await store.issueRoomTicket(req.get("Authorization").slice(7), room) });
  });
  app.post("/multiplayer/tickets/redeem", requireAuth, authLimiter, async (req, res) => {
    const { room, ticket } = req.body || {};
    if (typeof room !== "string" || !/^[A-Z0-9]{1,16}$/.test(room) ||
        typeof ticket !== "string" || !/^[0-9a-f]{64}$/.test(ticket)) return res.sendStatus(400);
    const userId = await store.redeemRoomTicket(room, ticket);
    if (!userId) return res.status(403).json({ error: "invalid room ticket" });
    res.json({ userId });
  });
  app.get("/player-data", requireAuth, async (req, res) => {
    res.json({ playerData: await store.getPlayer(req.user.id) });
  });
  app.put("/player-data", requireAuth, async (req, res) => {
    const body = req.body || {};
    for (const field of ["level", "xp", "coins"]) {
      if (body[field] !== undefined && !isInteger(body[field], field === "level" ? 1 : 0)) {
        return res.status(400).json({ error: `invalid ${field}` });
      }
    }
    if (body.selectedWeapon !== undefined &&
        (typeof body.selectedWeapon !== "string" || !body.selectedWeapon.trim() || body.selectedWeapon.length > 64)) {
      return res.status(400).json({ error: "invalid selectedWeapon" });
    }
    res.json({ playerData: await store.savePlayer(req.user.id, body) });
  });
  app.post("/scores", requireAuth, async (req, res) => {
    if (!isInteger(req.body?.score)) return res.status(400).json({ error: "score must be a non-negative 32-bit integer" });
    const skills = parseScoreSkills(req.body.skills);
    // Unity JsonUtility serializes an unset legacy run ID as an empty string.
    const runId = req.body.runId === "" ? null : req.body.runId ?? null;
    if (skills === null || (runId !== null && (typeof runId !== "string" || !/^[a-f0-9]{32}$/.test(runId)))) {
      return res.status(400).json({ error: "invalid skill records or runId" });
    }
    res.json({ playerData: await store.saveScore(req.user.id, req.body.score, skills, runId) });
  });
  app.get("/leaderboard", async (req, res) => {
    res.json({ entries: await store.leaderboard() });
  });
  app.get("/assets/lucide.js", (req, res) => res.sendFile(require.resolve("lucide/dist/umd/lucide.js")));
  app.use(express.static(path.join(__dirname, "..", "public"), { etag: false }));
  app.use((error, req, res, next) => {
    if (error.type === "entity.parse.failed") return res.status(400).json({ error: "invalid JSON" });
    if (error.type === "entity.too.large") return res.status(413).json({ error: "request too large" });
    console.error("Request failed:", error.code || "database error");
    res.status(503).json({ error: "database unavailable; please retry" });
  });
  return app;
}

module.exports = { createApp };
