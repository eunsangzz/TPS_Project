const crypto = require("node:crypto");
const fs = require("node:fs/promises");
const path = require("node:path");

function tokenHash(token) {
  return crypto.createHash("sha256").update(token).digest("hex");
}

function playerData(row) {
  return {
    userId: row.user_id, displayName: row.display_name,
    level: row.level, xp: row.xp, coins: row.coins, selectedWeapon: row.selected_weapon,
    bestScore: row.best_score, bestSkills: row.best_skills || [], bestRunId: row.best_run_id,
    lastLoginAt: row.last_login_at, updatedAt: row.updated_at,
  };
}

class PlayerStore {
  constructor(db) { this.db = db; }

  async initialize() {
    await this.db.query(await fs.readFile(path.join(__dirname, "schema.sql"), "utf8"));
    await this.db.query("DELETE FROM sessions WHERE expires_at <= NOW()");
  }

  async createSteamSession(steamId, displayName, ticket) {
    const id = "steam_" + tokenHash("steam:" + steamId).slice(0, 32);
    const token = crypto.randomBytes(32).toString("hex");
    // One statement rolls back the profile update if two requests race with the same proof.
    try {
      await this.db.query(
        `WITH profile AS (
           INSERT INTO players (user_id, display_name, coins) VALUES ($1, $2, 100)
           ON CONFLICT (user_id) DO UPDATE SET last_login_at = NOW(), display_name = EXCLUDED.display_name
           RETURNING user_id
         ) INSERT INTO sessions (token_hash, user_id, steam_ticket_hash, expires_at)
           SELECT $3, user_id, $4, NOW() + INTERVAL '12 hours' FROM profile`,
        [id, displayName, tokenHash(token), tokenHash(ticket)],
      );
    } catch (error) {
      if (error.code === "23505" && error.constraint === "sessions_steam_ticket_idx") return null;
      throw error;
    }
    return { token, user: { id, displayName } };
  }

  async authenticate(token) {
    const { rows } = await this.db.query(
      `SELECT p.user_id, p.display_name FROM sessions s
       JOIN players p ON p.user_id = s.user_id
       WHERE s.token_hash = $1 AND s.steam_ticket_hash IS NOT NULL AND s.expires_at > NOW()`,
      [tokenHash(token)],
    );
    if (!rows[0]) return null;
    return { id: rows[0].user_id, displayName: rows[0].display_name };
  }

  async issueRoomTicket(sessionToken, room) {
    const ticket = crypto.randomBytes(32).toString("hex");
    await this.db.query(
      `INSERT INTO room_tickets (session_hash, ticket_hash, room_code, expires_at)
       VALUES ($1, $2, $3, NOW() + INTERVAL '90 seconds')
       ON CONFLICT (session_hash) DO UPDATE SET ticket_hash = EXCLUDED.ticket_hash,
         room_code = EXCLUDED.room_code, expires_at = EXCLUDED.expires_at`,
      [tokenHash(sessionToken), tokenHash(ticket), room]);
    return ticket;
  }

  async redeemRoomTicket(room, ticket) {
    const { rows } = await this.db.query(
      `DELETE FROM room_tickets t USING sessions s WHERE t.session_hash = s.token_hash
       AND t.ticket_hash = $1 AND t.room_code = $2 AND t.expires_at > NOW() AND s.expires_at > NOW() AND s.steam_ticket_hash IS NOT NULL
       RETURNING s.user_id`, [tokenHash(ticket), room]);
    return rows[0]?.user_id;
  }

  async getPlayer(userId) {
    const { rows } = await this.db.query("SELECT * FROM players WHERE user_id = $1", [userId]);
    return playerData(rows[0]);
  }

  async savePlayer(userId, fields) {
    const { rows } = await this.db.query(
      `UPDATE players SET
        level = COALESCE($2, level), xp = COALESCE($3, xp), coins = COALESCE($4, coins),
        selected_weapon = COALESCE($5, selected_weapon), updated_at = NOW()
       WHERE user_id = $1 RETURNING *`,
      [userId, fields.level ?? null, fields.xp ?? null, fields.coins ?? null, fields.selectedWeapon ?? null],
    );
    return playerData(rows[0]);
  }

  async saveScore(userId, score, skills = [], runId = null) {
    // Keep the score and its build atomic. Only newer choices in that SAME run
    // may enrich a tied record; another run or stale retry cannot replace it.
    const revision = skills.reduce((total, skill) => total + skill.level, 0);
    const { rows } = await this.db.query(
      `UPDATE players SET
         best_score_at = CASE WHEN $2 > best_score THEN NOW() ELSE best_score_at END,
         best_skills = CASE WHEN $2 > best_score OR
           ($2 = best_score AND $4::text IS NOT NULL AND best_run_id = $4::text AND $5 > best_skill_revision)
           THEN $3::jsonb ELSE best_skills END,
         best_skill_revision = CASE WHEN $2 > best_score OR
           ($2 = best_score AND $4::text IS NOT NULL AND best_run_id = $4::text AND $5 > best_skill_revision)
           THEN $5 ELSE best_skill_revision END,
         best_run_id = CASE WHEN $2 > best_score THEN $4::text ELSE best_run_id END,
         best_score = GREATEST(best_score, $2), updated_at = NOW()
       WHERE user_id = $1 RETURNING *`,
      [userId, score, JSON.stringify(skills), runId, revision],
    );
    return playerData(rows[0]);
  }

  async leaderboard() {
    const { rows } = await this.db.query(
      `SELECT display_name, is_guest, best_score, best_skills FROM players WHERE best_score > 0
       ORDER BY best_score DESC, best_score_at ASC, user_id ASC LIMIT 10`,
    );
    return rows.map((row, index) => ({
      rank: index + 1, displayName: row.display_name, bestScore: row.best_score, isGuest: row.is_guest,
      bestSkills: row.best_skills || [],
    }));
  }
}

module.exports = { PlayerStore };
