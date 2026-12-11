async function issueUnityTokens(userId, env = process.env, send = fetch) {
  const { UNITY_PROJECT_ID: project, UNITY_ENVIRONMENT_ID: environment,
    UNITY_SERVICE_KEY_ID: key, UNITY_SERVICE_KEY_SECRET: secret } = env;
  if (!project || !environment || !key || !secret) throw new Error("Unity authentication is not configured");

  const scope = new URLSearchParams({ projectId: project, environmentId: environment });
  const exchange = await send(`https://services.api.unity.com/auth/v2/token-exchange?${scope}`, {
    method: "POST", signal: AbortSignal.timeout(8000),
    headers: { Authorization: "Basic " + Buffer.from(`${key}:${secret}`).toString("base64") },
  });
  if (!exchange.ok) throw new Error("Unity service authentication failed");
  const { accessToken } = await exchange.json();
  if (!accessToken) throw new Error("Missing Unity service token");
  const response = await send(`https://player-auth.services.api.unity.com/v1/projects/${encodeURIComponent(project)}/authentication/server/custom-id`, {
    method: "POST", signal: AbortSignal.timeout(8000),
    headers: { Authorization: `Bearer ${accessToken}`, "Content-Type": "application/json",
      UnityEnvironment: env.UNITY_ENVIRONMENT_NAME || "production" },
    body: JSON.stringify({ externalId: userId }),
  });
  if (!response.ok) throw new Error("Unity player authentication failed");
  const { idToken, sessionToken } = await response.json();
  if (!idToken || !sessionToken) throw new Error("Missing Unity player tokens");
  return { accessToken: idToken, sessionToken };
}

module.exports = { issueUnityTokens };
