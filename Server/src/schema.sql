CREATE TABLE IF NOT EXISTS players (
    user_id TEXT PRIMARY KEY,
    display_name VARCHAR(32) NOT NULL,
    is_guest BOOLEAN NOT NULL DEFAULT FALSE,
    level INTEGER NOT NULL DEFAULT 1 CHECK (level >= 1),
    xp INTEGER NOT NULL DEFAULT 0 CHECK (xp >= 0),
    coins INTEGER NOT NULL DEFAULT 0 CHECK (coins >= 0),
    selected_weapon VARCHAR(64) NOT NULL DEFAULT 'Rifle',
    best_score INTEGER NOT NULL DEFAULT 0 CHECK (best_score >= 0),
    best_score_at TIMESTAMPTZ,
    last_login_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS players_leaderboard_idx
    ON players (best_score DESC, best_score_at ASC, user_id ASC);
ALTER TABLE players ADD COLUMN IF NOT EXISTS best_skills JSONB NOT NULL DEFAULT '[]'::jsonb;
ALTER TABLE players ADD COLUMN IF NOT EXISTS best_run_id VARCHAR(32);
ALTER TABLE players ADD COLUMN IF NOT EXISTS best_skill_revision INTEGER NOT NULL DEFAULT 0;
CREATE TABLE IF NOT EXISTS sessions (
    token_hash TEXT PRIMARY KEY,
    user_id TEXT NOT NULL REFERENCES players(user_id) ON DELETE CASCADE,
    expires_at TIMESTAMPTZ NOT NULL
);
CREATE INDEX IF NOT EXISTS sessions_expiry_idx ON sessions (expires_at);

CREATE TABLE IF NOT EXISTS room_tickets (
    session_hash TEXT PRIMARY KEY REFERENCES sessions(token_hash) ON DELETE CASCADE,
    ticket_hash TEXT NOT NULL UNIQUE,
    room_code VARCHAR(16) NOT NULL,
    expires_at TIMESTAMPTZ NOT NULL
);

-- A NULL proof marks pre-Steam sessions. Preserve legacy rows but never accept them.
ALTER TABLE sessions ADD COLUMN IF NOT EXISTS steam_ticket_hash TEXT;
CREATE UNIQUE INDEX IF NOT EXISTS sessions_steam_ticket_idx ON sessions (steam_ticket_hash);
