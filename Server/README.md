# TPS Project Server

Node.js + PostgreSQL backend for Unity login, player data and a public top-ten leaderboard.

## Setup

Requires Node.js 22.9+ and PostgreSQL. The server intentionally refuses to start
without DATABASE_URL; it never reports a file-only save as a permanent DB save.

```powershell
cd Server
npm.cmd install
$env:DATABASE_URL = 'postgresql://USERNAME:PASSWORD@HOST:5432/DATABASE'
npm.cmd start
```

Alternatively, use a local `Server/.env` file with the keys in `.env.example`.
`.env` is ignored by Git. Keep DB credentials on the server, never in Unity.

## Render Setup (Existing tps-project Service)

1. Render Dashboard > New > Postgres. Use the same region and workspace as
   the existing web service. Name suggestion: `tps-project-db`.
2. Choose the plan yourself. Free Render Postgres expires after 30 days;
   it is a trial, not permanent free storage. Do not rely on it long term.
3. When the database is available, copy its **Internal Database URL**.
4. Open existing `tps-project` web service > Environment > Add Environment Variable:
   set `DATABASE_URL` to the Internal Database URL. Do not post it in chat or Git.
5. Keep Root Directory `Server`, Build Command `npm ci`, Start Command `npm start`.
   Deploy the updated code after the environment variable is configured.
6. Startup creates the tables and indexes automatically. Logs should show
   `TPS server ready. Storage: PostgreSQL`.
7. `/ping` must return `storage: "postgresql"`; `/leaderboard` should return
   `{"entries":[]}` before any scores are saved.

No cloud database is provisioned by these source files. Until DATABASE_URL is
configured and this revision is deployed, the current Render service still runs
the previous implementation.

For a connection from your PC, use the **External Database URL**, not the
internal URL. Configure TLS as directed by the provider; never disable certificate
verification to work around a connection failure.

Official docs: https://render.com/docs/postgresql-creating-connecting
Free plan limitations: https://render.com/docs/free

## Steam 계정 설정

1. Steamworks에서 게임 전용 App ID와 해당 앱에 접근 권한이 있는 Publisher Web API Key를 준비합니다. 서버 환경에 `STEAM_APP_ID`와 `STEAM_PUBLISHER_KEY`를 설정합니다. 키는 서버 비밀 설정에만 보관합니다. `480`은 서버가 거부합니다.
2. HTTPS 서버와 PostgreSQL을 구성합니다. Unity에는 전용 App ID와 HTTPS 주소만 설정합니다. 게임 로그인은 `POST /auth/steam` 하나만 사용하며 웹은 공개 순위만 표시합니다. 기존 로그인·가입·게스트와 브라우저 세션은 지원하지 않습니다.
3. Unity가 Steam에서 `tps-project` 용도로 발급받은 티켓을 보내면 서버가 [Steam AuthenticateUserTicket](https://partner.steamgames.com/doc/webapi/ISteamUserAuth#AuthenticateUserTicket)으로 검증합니다. 서버에 고정한 앱과 용도를 사용합니다. 인증 키·티켓·전체 요청 URL을 로그에 남기지 않습니다.
4. 검증된 Steam ID의 해시에서 내부 플레이어 ID를 만들고 표시용 닉네임과 기록을 저장합니다. 닉네임은 클라이언트 제공 값으로 신원 확인에 사용하지 않습니다. 세션 만료는 12시간이며 DB에는 토큰과 사용한 티켓의 해시를 보관합니다. 세션과 티켓 원문은 DB에 저장하지 않습니다.
5. 기존 계정·점수 행은 삭제하지 않습니다. 이전 세션은 Steam 증명이 없어 거부되며 기존 계정과 Steam 계정을 닉네임으로 연결하지 않습니다. 기존 비밀번호 해시가 있으면 운영자가 보관 정책에 따라 별도 처리해야 합니다.

## 협동 계정 인증 설정

Steam 검증을 마친 자체 세션의 Bearer 토큰으로 `POST /multiplayer/auth`를 호출합니다. 기존 Unity Custom ID 연동과 방 입장권 검증을 유지하며 Unity의 Steam 공급자와 이중으로 로그인하지 않습니다. 설정 누락 시 온라인 협동은 활성화되지 않습니다.

Unity Dashboard에서 게임과 같은 프로젝트·환경에 **Custom ID** 공급자를 활성화하고 서비스 계정에 **Player Authentication Token Issuer** 역할을 부여합니다. Render 웹 서비스 환경에 `UNITY_PROJECT_ID`, `UNITY_ENVIRONMENT_ID`, `UNITY_ENVIRONMENT_NAME`(현재 클라이언트는 `production`), `UNITY_SERVICE_KEY_ID`, `UNITY_SERVICE_KEY_SECRET`을 설정합니다. 서비스 계정 키는 서버에만 보관합니다. [Unity 공식 설정 절차](https://docs.unity.com/en-us/authentication/platform-signin/custom-id)

서버 시작 시 기존 스키마에 `room_tickets` 테이블을 추가합니다. `POST /multiplayer/tickets`는 방 코드에 묶인 90초짜리 입장권을 발급하고, 방장은 자신의 로그인 세션으로 `POST /multiplayer/tickets/redeem`을 호출해 1회 사용 처리된 계정 ID를 확인합니다. 이전 입장권은 같은 로그인 세션이 새로 발급받으면 무효가 됩니다.

## Score Flow

- Every run starts at score zero. Enemy kills enqueue the running total.
- Unity sends `POST /scores` with a Bearer token and an immutable run snapshot:
  `{ "score": 500, "runId": "0123456789abcdef0123456789abcdef", "skills": [{ "id": "PowerRounds", "level": 2 }] }`.
  Skill IDs match the Unity enum; permanent skills store their level and repeatable
  rewards store their selection count. Unknown IDs, duplicate IDs and invalid levels
  are rejected. Older clients may omit `skills` and `runId`.
- PostgreSQL updates `best_score = GREATEST(best_score, submitted_score)` atomically.
  The same statement stores that record's skill snapshot and run ID. Lower scores,
  retries and simultaneous submissions cannot mix builds from different runs.
- A tied score updates skills only for the same run and a newer selection count.
  This records a stage reward even when the player dies before their next kill.
  A different run with the same score preserves the earlier record and build.
- `GET /player-data` returns `bestScore`, `bestSkills` and `bestRunId` on login.
- `GET /leaderboard` is public and returns up to ten positive scores, highest first.
  Entries include `bestSkills` but not private run IDs. Ties use the earliest
  record timestamp, then a stable user ID ordering.
- The Login scene creates its UI automatically, including ranking refresh and
  loading/empty/error states. No new scene objects need to be wired in Inspector.
- The HUD shows the current run, confirmed personal best and save status.
- On death, the result overlay pauses gameplay. `RETURN TO LOGIN` opens Login
  again. The persistent GameSession keeps pending HTTP saves alive across scenes.
- Pending scores, run IDs and skill snapshots are saved together locally by user ID,
  retried with backoff, and removed after confirmation or supersession by a newer
  record. Reopening the game and signing
  into the same account retries a pending save. Force-quitting before success
  cannot guarantee the server has received it yet.
- 공개 순위에는 닉네임, 점수, 스킬 기록을 표시합니다. 플레이어가 보내는 점수는 형식만 확인하므로 경쟁 보상에는 별도 서버 판정이 필요합니다.

## Tests

Windows PowerShell

```powershell
cd Server
npm.cmd test
```

macOS 터미널

```bash
cd Server
npm test
```

테스트는 모의 Steam 검증기를 사용하며 실제 게임 키를 읽거나 외부에 티켓을 전송하지 않습니다.

Tests run the actual SQL and HTTP endpoints against PGlite (an embedded PostgreSQL
engine) in a temporary directory, including closing/reopening the DB. This checks
persistence, isolation, retries, concurrent records, top-ten ordering and expiry.
It does not validate your Render credentials, network or TLS configuration.

For isolated browser testing without touching Render data, run `npm.cmd run preview`
and open `http://127.0.0.1:3100`. This uses an explicitly local PGlite test database
under ignored `Server/data/web-preview`; it is not the production server or a
fallback for a missing DATABASE_URL. Change PREVIEW_PORT if 3100 is occupied.

## Test

Open this URL in a browser:

```text
http://localhost:3000/ping
```

Expected response:

```json
{
  "message": "pong",
  "storage": "postgresql",
  "serverTime": "2026-08-31T00:00:00.000Z"
}
```
