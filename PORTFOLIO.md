# Unity TPS 협동 전투와 임무

## 시연 자료

- [2분 기술 소개](PortfolioOutput/TPS-Portfolio.mp4)에는 웨이브 데이터, 서버 판정, 임무, 동료 구조, 성장과 검증 결과를 담았다.
- [30초 게임 영상](PortfolioOutput/TPS-Gameplay.mp4)에서 돌진과 회피, 카드 선택, 2인 구조, 보스 3단계와 결과 화면을 볼 수 있다.
- [기술 포트폴리오 7장](PortfolioOutput/TPS-Expansion.pptx)은 위 기능을 설명하는 별도 자료다. 기존 포트폴리오는 보존했다.

솔로 영상은 Unity 에디터의 실제 MainScene을 3웨이브부터 실행했다. 촬영 코드가 카메라, 적 배치, 무적, 피해량과 선택 입력을 제어했다. 협동 장면은 Windows 개발 빌드의 전용 서버와 두 클라이언트 중 한 명의 화면이다. 촬영에 사용한 동료 다운과 구조 입력은 자동 검사에서 발생시켰다. 배경음은 게임에서 생성하는 보스 테마를 영상에 맞게 편집했다. 영상의 클리어 시간과 점수는 밸런스 지표로 사용하지 않는다.

## 워든의 거리별 공격과 회피 판정

[점프·회전·광역 충격파 시연](PortfolioOutput/Warden-Patterns.mp4)은 챌린지 5웨이브를 30fps로 촬영했다. 플레이어와의 거리, 보스 체력, 시점과 회피 입력을 제어하고 지원군의 행동을 껐다. 공격 선택과 피해는 실제 게임 코드가 처리했다. 왼쪽 위 설명과 배경음, 효과음은 촬영 후 편집했다.

- 점프는 NavMesh와 장애물을 검사해 착지점을 정한다. 예고 이후에는 대상을 다시 추적하지 않는다. 착지 시 지면 이동을 복원한다.
- 회전은 검이 통과한 각도, 충격파는 고리가 통과한 반경을 이전 프레임부터 검사한다. 각 플레이어가 한 공격에서 피해를 받는 횟수는 최대 한 번이다. 회피로 무효화한 판정도 다시 적용하지 않는다.
- Windows 11과 Unity 6000.6.3f1에서 무적을 끄고 점프 피해 30, 회전 피해 24, 구르기로 충격파 통과, 세 번째 공격 후 무력화를 확인했다. 전용 서버와 클라이언트 두 개로 실행한 Windows 개발 빌드에서는 양쪽에 전달된 공격 상태와 점프 높이, 착지 위치를 검사했다. 협동 검사는 그래픽을 끈 상태에서 진행했다.
- 에디터 검사에는 그래픽을 켠 Unity 배치 모드에서 `-executeMethod EncounterShowcase.RunBatch -noSteam -patternTest`를 사용한다. 캡처는 `TpsProject/Logs/Patterns/`에 저장한다. 로컬 검증 기록은 `TpsProject/Logs/` 아래 `Patterns2.log`, `PatternSolo.log`, `Demo-challengePatterns-3d6d50/`에 있다.

## 전투 조명과 회피 동작

[전투 연출 시연](PortfolioOutput/Warden-CombatFX.mp4)에는 총구 섬광, 교회 앞마당의 조명 전환, 워든 처치와 결과 화면이 나온다. Unity Play 모드에서 카메라와 발사 시점, 보스 체력을 제어해 30fps로 촬영했다. 시연 영상의 음향은 게임 테마와 발사음, 합성 저음을 편집해 넣었다.

- 워든 체력이 50%에 도달하면 교회의 가로등과 햇빛이 청색으로, 25%에 도달하면 적색으로 변한다. 협동 클라이언트는 서버에서 받은 보스 페이즈로 조명을 재생한다.
- 보스를 처치하면 약 2.6초 동안 카메라가 쓰러지는 워든을 비추고 섬광과 불꽃이 퍼진다. 이 시간은 클리어 기록에 들어가지 않는다.
- 사격 연출에는 [Kenney Particle Pack 1.1](https://kenney.nl/assets/particle-pack)의 CC0 텍스처 4종을 사용했다. [라이선스 원문](TpsProject/Assets/Resources/CombatParticles/License.txt)을 포함했다. 장면마다 파티클 시스템과 발사 조명 하나를 재사용한다. 스킨 메시의 움직임에 맞춰 섬광과 궤적을 표시하고 기존 명중 판정은 유지한다.

[구르기 전후 비교](PortfolioOutput/Dodge-Comparison.mp4)는 같은 위치에서 촬영한 화면을 정상 속도와 1/3 속도로 보여 준다. 휴머노이드의 어깨와 등, 다리 위치로 지면 접촉을 추정해 시각 모델의 높이를 조절한다. 물리 루트, 이동 거리와 무적 판정은 기존 값을 사용한다. 평지 60fps 검사에서 이동 거리는 4.65m였다.

## 워든 등장과 교회 앞마당

[등장부터 첫 돌진까지 9.5초](PortfolioOutput/Warden-Arrival.mp4)는 챌린지 5웨이브의 게임 카메라로 촬영했다. 에디터에서 미리보기 무적을 켜고 첫 돌진에 맞춰 회피를 자동 입력했다. 배경음은 게임의 보스 테마를 편집해 넣었다. 아래의 이전 동작·밸런스 영상에는 전투장 추가 전의 지형이 나온다.

- 기존 플레이 맵의 교회, 묘지 바닥, 담장, 가로등, 묘비를 다시 배치했다. 약 40 × 40m 안에 보스가 돌진할 중앙 통로와 측면 우회로를 두었다. 중앙의 석재 문양에는 충돌을 꺼서 회피 동작이 걸리지 않는다.
- 솔로와 협동에서 마지막 웨이브에만 전투장을 불러온다. 워든이 몸을 일으켜 검을 드는 동안 전투 입력과 피해를 막고, 협동에서는 서버가 정한 종료 시각에 맞춰 두 화면이 전투로 전환된다.
- Windows 11과 Unity 6000.6.3f1에서 경로 검사, 솔로 전 구간 Play 검사, 워든 동작과 피격 검사, Windows 개발 빌드의 서버 1개와 클라이언트 2개 자동 검사를 통과했다. 협동은 그래픽을 끈 상태로 두 클라이언트의 전투장 이동, 등장 상태, 내려찍기, 피격 효과와 클리어를 검사했다. Mac은 Apple Silicon용 빌드만 확인했다.
- 로컬 검증 기록은 `TpsProject/Logs/` 아래 `CourtBake2.log`, `CourtSolo.log`, `CourtIntro2.log`, `CourtWardenTests.log`, `Demo-challengeCourt-c13752/`에 있다.

## Warden 전용 동작과 피격 표현

[보스 동작 시연 영상](PortfolioOutput/Warden-Motion.mp4)은 Unity 에디터에서 공격 순서와 피격 시점을 제어해 촬영했다. 영상의 배경음과 효과음은 게임 내 합성 방식을 사용해 장면에 맞춰 편집했다.

- `WardenMotion.cs`는 기존 Humanoid 애니메이션에 돌진 준비와 돌진, 휘두르기, 내려찍기, 지원군 소환, 무력화 동작을 더한다. 무릎을 굽힐 때 발목 위치를 유지하고 상체와 어깨 장식이 함께 움직인다. 다음 프레임의 Animator 평가 전에 원래 자세를 복원한다.
- `WardenEffects.cs`는 공격 궤적, 충격파와 피격 지점의 불꽃을 표시한다. 일반 피격은 주황색, 무력화 중 피격은 푸른색으로 구분한다. 갑옷 전체의 색 변화는 연속 피격 중에도 0.36초 이상의 간격을 둔다. 체력 바에는 최근 감소량이 잠시 남는다.
- `SpecialEnemy.cs`가 결정한 공격 종료 시각을 기준으로 각 화면에서 같은 동작을 재생한다. `CoopEnemy.cs`는 서버가 판정한 피격 위치와 방향을 보스의 로컬 좌표로 보내고 클라이언트는 화면에 표시 중인 보스의 위치에 맞춰 복원한다. 피격 효과 패킷이 유실돼도 체력과 공격 판정은 유지된다.

그래픽을 지원하는 Unity 배치 실행에서 `-batchmode -noSteam -executeMethod EncounterShowcase.RunBatch -wardenTest`를 지정한다. `-nographics`와 `-quit`은 생략한다. 손과 머리 높이, 휘두르기 범위, 무력화 자세, 피격 파티클, 공격 상태와 피해 배율 보존, 종료 시 효과 정리를 검사하고 `TpsProject/Logs/WardenTest/`에 프레임을 저장한다.

Windows 11과 Unity 6000.6.3f1에서 솔로 내려찍기 중 손목이 머리보다 최대 0.57m 높이 올라갔다. 전용 서버 한 개와 클라이언트 두 개를 실행한 검사에서는 양쪽 모두 내려찍기 준비 중 손목이 머리보다 0.22m 높아진 시점에 도달한 뒤 피격 파티클 13개를 감지했다. 협동 검사는 그래픽을 끈 개발 빌드에서 뼈 위치와 파티클 개수를 확인했다. 솔로는 렌더링한 프레임을 확인했다. 로컬 기록은 `TpsProject/Logs/`의 `WardenFX2.log`, `WardenFullSolo.log`, `Demo-challengePose-ad1456/`에 있다.

## 챌린지 밸런스 조정

[조정 후 보스전 27초 영상](PortfolioOutput/Warden-Balance.mp4)은 5웨이브에서 시작한 별도 플레이 기록이다. Windows 11의 Unity 6000.6.3f1 에디터에서 시드 217과 초당 30프레임을 사용했다. 화면과 상태를 확인하며 시간 구간별로 이동, 회피, 공격을 입력하고 같은 입력을 재생해 기록했다. 가까운 적을 따라가는 시점 보조를 사용했다. 미리보기 무적과 강제 피해는 껐으며 보스전은 체력 100과 기본 근접 장비로 시작했다. 앞 웨이브에서 얻은 강화는 없다. 첫 15초 이동 구간을 생략하고 게임의 보스 테마를 편집해 넣었다.

| 관찰 | 조정과 재검사 |
| --- | --- |
| 보스가 14.9m에서 예고한 뒤 제자리에서 무력화됐다. 수평 충돌 검사에 바닥이 포함됐다. | 첫 돌진은 5~12m 안에서 경로가 열렸을 때 시작한다. 같은 장소에서 그대로 맞으면 피해 30, 옆으로 구르면 피해 0이었다. |
| 보스 지원군이 플레이어로부터 40~60m 떨어져 전투에 늦게 합류했다. | 단계마다 방패형과 지원형을 한 번씩 부른다. 모든 플레이어와 8m 이상 떨어진 보스 주변의 이동 가능한 지점을 찾는다. 영상에서 두 적은 각각 플레이어로부터 9.2m와 12.1m 거리에 나타났다. |
| 돌진을 피한 뒤 기본 공격이 약 0.67초마다 들어왔다. | 돌진형과 방패형의 기본 공격 간격을 약 1.18초로 늘렸다. 돌진형 체력은 210에서 180으로 내렸다. 3웨이브에서 같은 입력을 재생했을 때 약 12초 시점의 남은 체력은 1에서 43으로 늘었다. 적의 이동과 원거리 피격도 달라져 특정 수치 하나의 효과로 해석하기 어렵다. |

5웨이브 기록은 약 40초, 남은 체력 44였다. 상대 위치와 시점 보조의 영향을 받는 단일 사례다. 1~5웨이브 전체 난이도와 일반 플레이어의 클리어 시간은 별도로 확인해야 한다. 로컬 로그는 `TpsProject/Logs/BalanceBase.txt`, `BalanceLane.txt`, `BossVerification.txt`에 있다.

## 구현 구조

아래 소스 경로의 기준은 `TpsProject/Assets/`다.

| 기능 | 핵심 파일 | 설계와 확인할 지점 |
| --- | --- | --- |
| 모드와 편성 | `Scripts/EnemySpawnCatalog.cs`, `Resources/EncounterCatalog.asset` | 솔로와 협동이 같은 챌린지 웨이브 데이터를 읽는다. 기본 편성은 4·6·7·11·1명이다. 협동은 2~4웨이브 근접형을 한 명씩 추가하고 체력에 1.35배를 적용한다. |
| 진행과 승패 | `Scripts/StageManager.cs`, `Scripts/CoopMatchController.cs` | 아직 등장하지 않은 적도 잔여 수에 포함한다. 마지막 보스가 죽으면 지원군을 정리하고 6웨이브를 생성하지 않는다. 협동에서 동시에 전멸하면 패배가 우선이다. |
| 특수 적 | `Scripts/SpecialEnemy.cs`, `Scripts/SpecialEnemyVisuals.cs`, `Scripts/CoopEnemy.cs` | 돌진형의 경로 예고, 방패형의 정면 방어, 지원형의 회복과 보스 상태를 처리한다. 협동 서버가 방향과 종료 시점을 결정하며 각 클라이언트가 화면과 음향을 재생한다. |
| 보스 | `Scripts/SpecialEnemy.cs` | 체력 50%, 25%에서 행동이 바뀐다. 돌진, 근거리 범위 공격과 지원군 소환을 사용한다. 돌진을 벽으로 유도하면 4초, 일반 공격 패턴을 3회 마치면 2.5초 동안 무력화된다. 이때 받는 피해는 1.5배다. |
| 성장 | `Scripts/SkillGrowth.cs`, `Scripts/TimedEffect.cs`, `Scripts/EnemyTimedEffects.cs` | 스킬 조합, 보호막, 감속, 화상, 경직과 처치 보너스를 관리한다. 협동은 서버에서 카드 선택 라운드와 다시 뽑기 여부를 확인한다. 근접 충격파는 솔로 전용이다. |
| 임무 | `Scripts/SoloMission.cs`, `Scripts/MissionDisplay.cs` | 도달 가능한 구역을 찾고 위치, 진행률, 기한을 표시한다. 구역에 머무르면 장치가 자동 활성화된다. 임무 편성은 MissionRules에서 관리한다. |
| 협동 | `Scripts/CoopSupport.cs`, `Scripts/CoopPlayer.cs`, `Scripts/CoopMovement.cs` | 거리, 장애물, 이동과 피격을 서버에서 검사한다. 구조, 핑과 회피를 지원한다. 구조 횟수, 다운 횟수, 보스 피해를 기록한다. |
| 개발 도구 | `Editor/StageEditorWindow.cs`, `Scripts/CoopPlayerDebug.cs` | 선택 웨이브 재생, 적 추가, NavMesh 표시, 30·50·100명 부하 장면을 지원한다. 협동 개발 빌드에서 F3은 네트워크 통계, F4는 예측·승인 위치와 첫 명중 대상의 과거·현재 위치를 표시한다. 호스트의 명중 표시는 현재 위치만 사용한다. |
| 성능 | `Scripts/TimedMeshPool.cs`, `Scripts/EnemyPerception.cs`, `Scripts/PlayerHUD.cs` | 일부 시각 효과를 재사용하고 감지용 버퍼를 재사용한다. 점수 UI는 적 생성 이벤트를 구독한다. 적 자체의 생성·해제는 기존 방식을 유지한다. |

기존 캐릭터 리그를 유지하고 어깨 장식에 [Kenney Space Kit](https://kenney.nl/assets/space-kit)의 CC0 모델을 가공해 사용했다. 원본 모델명과 가공 내용은 `Resources/KenneyShoulder.obj` 상단에 적었다.

## 2026-12-14 검증

Windows 11 x64, Unity 6000.6.3f1, Ryzen 9 7900X3D, RTX 3070 환경에서 검사했다. 아래 로그는 이 PC의 `TpsProject/Logs/`에만 있다. 개발 빌드가 아닌 배포용 설정은 검증하지 않았다.

| 범위 | 결과 | 로그 |
| --- | --- | --- |
| C#과 Unity 전체 컴파일 | 통과. Unity 컴파일과 두 대상의 플레이어 빌드에서 확인했다. 별도 전체 프로젝트 dotnet 빌드는 수행하지 않았다. | `FinalEncounterRules.log`, `DemoBuild3.log`, `DemoMacBuild.log` |
| 에디터 규칙 | 편성, 보상 범위, 특수 적, 스킬, 추출 조건, 협동 규칙, 기존 적 전투 회귀 13건 통과 | `FinalEncounterRules.log` |
| 에디터 Play | 솔로 도전과 임무에서 적 구성, 스킬 선택과 최종 결과 통과. 별도 검사에서 실제 마우스 카드 선택과 입력 차단, 사망 시 취소 확인 | `FinalChallengeSolo.log`, `FinalMissionSolo.log`, `FinalSkillPlay.log` |
| Windows 실행 파일 | Win64 개발 빌드 성공. 서버도 같은 실행 파일을 사용한다. | `DemoBuild3.log` |
| macOS 실행 파일 | Windows에서 Apple Silicon 개발 앱 생성 성공. macOS 실행은 미검증 | `DemoMacBuild.log` |
| 서버 1개와 클라이언트 2개 | 각각 별도 프로세스에서 챌린지 클리어, 임무 탈출, 구조·핑·회피·재경기, 이동 예측과 서버 권한, 사격 지연 보상 통과 | `Demo-{challenge,mission,team,authority,lag}Final-*/`의 `server.log`, `a.log`, `b.log` |
| 로컬 호스트와 클라이언트 | 협동 스킬 7종, 다시 뽑기, 중복·기한 초과 요청 거부, 사망·부활·전멸, 종료 후 정리 통과 | `DemoPairFinal-host.log`, `DemoPairFinal-client.log` |
| 접속 복구 | 로딩 중 퇴장, 로딩 기한 강제 만료 후 대기실 복구와 챌린지 재실행 통과 | `CoopRuns-5c3a0a8063474b258827e39cbdc31bb7/` |

자동 검사는 한 PC의 루프백에서 입력, 적 행동과 처치를 제어한다. 지연과 유실은 검사 코드가 주입한다. 실제 인터넷 품질이나 두 사람의 조작감은 측정하지 않았다. 빌드에는 기존 사용 중단 API와 충돌 메시 사전 베이크 관련 경고가 남는다.

## 검사 재현

[README의 빌드 명령](README.md#빌드와-검증-명령)에서 규칙 검사 메서드를 `EncounterChecks.RunBatch`로 바꾸면 새 규칙과 기존 적 전투 회귀 검사를 함께 실행한다. 솔로는 `ChallengePlayChecks.RunBatch`를 사용하고 `-quit`을 뺀다. 임무 검사 때는 `-missionTest`를 추가한다. `EncounterShowcase.RunBatch`는 그래픽이 필요하므로 `-nographics`와 `-quit`을 모두 빼고 실행한다.

Windows PowerShell에서 저장소 루트를 기준으로 실행한다.

```powershell
./Tools/Test-Coop.ps1 -Scenario challenge,mission,team
./Tools/Test-Coop.ps1 -Scenario authority,lag,loading,timeout
# 매 시나리오에 새 프로세스를 사용하며 마지막 묶음이 끝날 때까지 기다린다.
./Tools/Test-Coop.ps1 -Scenario team,challenge,mission -RepeatMinutes 30
```

개발 빌드에서 `-noSteam -stressEnemies 100 -stressQuick`을 지정하면 2초 준비 후 5초간 측정한다. 적 수는 30, 50, 100 중 선택한다. `-stressQuick`을 빼면 매회 30초 준비와 60초 측정을 3회 수행한다. `-nographics`는 사용하지 않는다.

개발 중 Windows 빌드에서 숨긴 창으로 1280×720, 각 1회씩 짧은 검사를 실행했다. 측정 중 적 수가 유지되는지 확인했다. GPU 표본이 없어 이 수치로 실플레이 FPS나 최적화 개선률을 추정할 수 없다.

| 적 수 | 평균 프레임 시간 | p99 | 프레임당 GC 할당 | 로컬 로그 |
| --- | ---: | ---: | ---: | --- |
| 30 | 0.898 ms | 1.127 ms | 205 B | `DemoPerfQuick-30.log` |
| 50 | 1.171 ms | 1.731 ms | 332 B | `DemoPerfQuick-50.log` |
| 100 | 1.757 ms | 2.624 ms | 791 B | `DemoPerfQuick-100.log` |

## 남은 작업

1. 최신 빌드로 Windows와 Mac에서 두 사람이 챌린지를 한 판 플레이한다. 돌진 경로의 가독성, 구조 중단 피드백과 보스 체력 배율을 먼저 확인한다.
2. F3·F4 화면을 실제 기기에서 확인하고, 동일한 조건의 전후 성능 측정과 30분 연속 세션 검사를 진행한다. 위 반복 명령은 매번 프로세스를 다시 시작하므로 단일 세션 내 누적 문제는 별도 검사해야 한다.
3. 진행 중 연결이 끊기면 현재 판은 종료된다. 30초 내 본인 재접속과 상태 복원, 중복 세션 제어, Steam 친구 초대는 남아 있다. Steam 실계정 온라인 검증에는 전용 App ID와 인증 서버 설정이 필요하다. 개발용 Direct IP는 인증을 제공하지 않는다.
