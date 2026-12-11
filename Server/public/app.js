/* global lucide */
"use strict";

const element = (id) => document.getElementById(id);
const number = new Intl.NumberFormat("ko-KR");
let refreshBusy = false;

const skillNames = {
  PowerRounds: "강화 탄환", PiercingRounds: "관통 탄환", HeavyStrike: "강타",
  WideSwing: "넓은 휘두르기", AmmoRecovery: "탄약 회수", Toughness: "강인함",
  FirstAid: "응급 처치", Vitality: "체력 보강", Supply: "보급 지원",
  RifleUnlock: "소총 해금", ShotgunUnlock: "샷건 해금", SniperUnlock: "저격총 해금",
  LifeSteal: "흡혈", RifleUpgrade: "라이플 강화", ShotgunUpgrade: "샷건 강화", SniperUpgrade: "저격총 강화",
};

function renderSkills(container, records, collapsible = false) {
  const skills = Array.isArray(records) ? records.filter((skill) => skill && Object.hasOwn(skillNames, skill.id) && Number.isInteger(skill.level) && skill.level > 0) : [];
  container.replaceChildren();
  if (skills.length === 0) { container.textContent = "선택 기록 없음"; return; }
  let parent = container;
  if (collapsible) {
    parent = document.createElement("details");
    const summary = document.createElement("summary");
    summary.textContent = `선택 스킬 ${skills.length}종`;
    parent.append(summary);
    container.append(parent);
  }
  const list = document.createElement("ul");
  for (const skill of skills) {
    const item = document.createElement("li");
    const bonus = ["FirstAid", "Vitality", "Supply"].includes(skill.id);
    const unlock = ["RifleUnlock", "ShotgunUnlock", "SniperUnlock"].includes(skill.id);
    item.textContent = `${skillNames[skill.id]} ${bonus ? `${skill.level}회` : unlock ? "획득" : `Lv.${skill.level}`}`;
    list.append(item);
  }
  parent.append(list);
}

function message(id, text = "", error = false) {
  element(id).textContent = text;
  element(id).dataset.error = String(error);
}

async function api(path) {
  const response = await fetch(path, { credentials: "omit", cache: "no-store" });
  if (!response.ok) throw new Error("순위를 불러오지 못했습니다. 잠시 후 다시 시도하세요.");
  return response.json();
}

async function loadRanking() {
  const data = await api("/leaderboard");
  if (!Array.isArray(data.entries)) throw new Error("순위 응답을 확인할 수 없습니다.");
  const fragment = document.createDocumentFragment();
  for (const entry of data.entries) {
    const row = document.createElement("tr");
    for (const value of [String(entry.rank).padStart(2, "0"), entry.displayName, number.format(entry.bestScore)]) {
      const cell = document.createElement("td");
      cell.textContent = value;
      row.append(cell);
    }
    if (entry.isGuest) {
      const badge = document.createElement("span");
      badge.className = "guest-tag";
      badge.textContent = "GUEST";
      row.children[1].append(badge);
    }
    const build = document.createElement("div");
    build.className = "record-skills";
    renderSkills(build, entry.bestSkills, true);
    row.children[1].append(build);
    fragment.append(row);
  }
  element("ranking-body").replaceChildren(fragment);
  element("empty-ranking").hidden = data.entries.length > 0;
  message("ranking-message");
  element("updated-at").textContent = new Date().toLocaleTimeString("ko-KR", { hour: "2-digit", minute: "2-digit" }) + " 갱신";
  element("connection").textContent = "서버 연결됨";
  element("connection").dataset.state = "online";
}

async function refresh() {
  if (refreshBusy) return;
  refreshBusy = true;
  element("refresh-button").disabled = true;
  message("ranking-message", "순위를 불러오는 중입니다.");
  try {
    await loadRanking();
  } catch (error) {
    message("ranking-message", error.message, true);
    element("connection").textContent = "서버 응답 없음";
    element("connection").dataset.state = "offline";
  }
  refreshBusy = false;
  element("refresh-button").disabled = false;
}

element("refresh-button").addEventListener("click", refresh);
lucide.createIcons();
refresh();
