// Keep the publisher key on this server. Never log the URL, ticket or raw Valve response.
async function verifySteamTicket(ticket, env = process.env, send = fetch) {
  const appid = env.STEAM_APP_ID;
  const key = env.STEAM_PUBLISHER_KEY;
  if (!key || !/^[1-9][0-9]{0,9}$/.test(appid) || appid === "480" || Number(appid) > 4294967295)
    throw new Error("Steam authentication is not configured");

  const url = new URL("https://partner.steam-api.com/ISteamUserAuth/AuthenticateUserTicket/v1/");
  url.search = new URLSearchParams({ appid, ticket, identity: "tps-project" });
  const response = await send(url, {
    headers: { "x-webapi-key": key }, redirect: "error", signal: AbortSignal.timeout(8000),
  });
  if (!response.ok) throw new Error("Steam verification unavailable");
  const result = (await response.json())?.response?.params;
  if (result?.result !== "OK" || typeof result.steamid !== "string" || !/^[0-9]{17}$/.test(result.steamid))
    return null;
  return result.steamid;
}

module.exports = { verifySteamTicket };
