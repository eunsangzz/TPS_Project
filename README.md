# TPS Project

Unity `6000.6.3f1` 프로젝트는 `TpsProject/`에 있습니다. 계정·솔로 기록 서버는 `Server/README.md`를 참고합니다.

## 2인 협동 테스트

같은 버전의 Windows 빌드 폴더 전체를 각 PC에 복사합니다. `TPSCoop.exe`만 복사하면 실행되지 않습니다.

1. 로그인 화면에서 **CO-OP TEST (2 PLAYERS)**를 선택합니다. 기존 계정 로그인은 필요하지 않습니다.
2. 한 명은 **CREATE ROOM**, 다른 한 명은 표시된 코드를 입력하고 **JOIN**을 선택합니다.
3. 방장 화면에서 두 명 접속을 확인하고 **START MATCH**를 누릅니다.
4. WASD 이동, Shift 달리기, 마우스 시점, 우클릭 조준, 좌클릭 소총 발사, R 재장전, Esc 메뉴를 사용합니다. **Tab을 누르는 동안** 현재 판의 전투 기록과 본인 스킬을 확인합니다.
5. 한 명이 죽으면 생존자를 관전하고 다음 웨이브에 부활합니다. 둘 다 죽으면 종료합니다.
6. **LEAVE MATCH**로 돌아와 새 방을 만들 수 있습니다. 플레이 도중 연결이 끊기면 해당 판은 종료됩니다.

아군 피해는 없고 팀 점수는 해당 판에서만 표시됩니다. 기존 랭킹·DB에는 협동 기록을 저장하지 않습니다. 웨이브 시작 시 탄약 보충과 시작 무적을 적용하며, 생존자 체력은 유지합니다. 추가 무기·근접·회피·엄폐, 진행 중 합류·재접속·방장 교체는 이 버전 범위에 포함되지 않습니다.

### Tab 전투 기록과 협동 스킬

- 솔로는 본인 K/D/A와 선택 스킬, 협동은 두 사람의 K/D/A와 **본인 스킬만** 표시합니다. Tab을 놓으면 닫히며 전투·시간·커서는 바뀌지 않습니다. Esc 메뉴·입력창·포커스 상실에서는 숨깁니다. 관전·결과·스킬 선택 화면에서도 확인할 수 있고 Tab 중에는 가려진 스킬 카드를 선택할 수 없습니다.
- 킬은 마지막 유효 타격자에게, 어시스트는 같은 적에게 실제 피해를 준 다른 플레이어에게 한 번 부여합니다. 어시스트에는 시간 제한이 없고 적의 회복·기여자의 사망으로 사라지지 않습니다. 사망은 한 번씩 누적하며 부활해도 유지됩니다. 새 판에서 기록을 초기화하고 솔로 어시스트는 0입니다.
- 웨이브 완료 후 각자 제시된 3개 카드 중 하나를 선택합니다. **30초 안에 고르지 않으면 첫 번째 카드가 자동 선택**됩니다. 둘 다 고르면 기존 웨이브 대기 시간 후 진행하며, 사망자도 보상을 선택하고 다음 웨이브에 부활합니다.
- 협동 스킬은 소총 강화·관통탄·흡혈·최대 체력 강화·응급 회복·활력·탄약 보급입니다. 솔로 효과와 최대 레벨을 재사용하며, 기본 소총 해금·다른 무기·근접 카드는 제시하지 않습니다. 영구 강화가 부족해지면 반복 보상으로 3개 후보를 채웁니다.
- 관통탄은 두 번째 적에게 50% 피해를 주고 벽은 통과하지 않습니다. 흡혈은 발사당 한 번, 보급은 다음 웨이브 예비 탄약에만 +15를 적용합니다. 사망 상태에서 회복 카드를 골라도 즉시 부활하지 않으며, 다음 웨이브에는 강화된 최대 체력으로 부활합니다.
- 협동 스킬 후보·획득·효과와 개인 기록은 방장이 확정합니다. 이전 빌드와 호환되지 않으므로 **두 PC 모두 같은 새 빌드**를 사용해야 합니다.

## 네트워크 구성

### 로컬 전용 서버와 직접 접속

Unity `6000.6.3f1`의 같은 Windows 빌드로 **서버 1개 + 플레이어 2개**를 실행합니다. 서버는 플레이어 없이 `StartServer()`로 실행되며, 이 경로는 Unity Authentication/Lobby/Relay와 기존 계정 서버를 사용하지 않습니다. 첫 버전은 Windows 플레이어 실행 파일의 화면 없는 실행 방식이며 Dedicated Server 빌드 모듈 최적화는 적용하지 않았습니다.

저장소 루트의 Windows PowerShell에서:

```powershell
$coopExe = Join-Path (Get-Location) 'TpsProject/Builds/CoopWindows/TPSCoop.exe'
$serverLog = Join-Path (Get-Location) 'TpsProject/Logs/CoopDedicated.log'
# 서버: 모든 로컬 IPv4 인터페이스의 UDP 7777에서 수신합니다.
$coopServer = Start-Process $coopExe -ArgumentList "-batchmode -nographics -coopServer -coopPort 7777 -logFile `"$serverLog`"" -WindowStyle Hidden -PassThru
$coopServer.Id
```

플레이어는 게임의 **CO-OP TEST → MODE: RELAY (SWITCH)** 버튼으로 **DIRECT IP**를 선택합니다. 같은 PC에서는 `127.0.0.1`과 `7777`을 입력하고 JOIN을 누릅니다. 같은 공유기의 다른 PC에서는 **서버 PC의 LAN IPv4 주소**를 입력합니다. Windows에서 `ipconfig`로 확인할 수 있으며, `0.0.0.0`은 접속 주소로 입력하지 않습니다. Windows 방화벽은 서버 실행 파일의 개인 네트워크 UDP 수신을 허용해야 합니다. 이 작업은 방화벽을 자동 변경하지 않습니다.

두 플레이어가 각각 **READY**를 눌러야 맵을 로드하고 전투를 시작합니다. 시작 전에는 **CANCEL READY**로 준비를 취소할 수 있습니다. 대기 중 한 명이 퇴장하면 남은 사람의 준비도 해제됩니다. 경기 도중에는 추가 참가를 받지 않습니다. 전멸 결과는 퇴장 전까지 표시하며, 경기·결과 화면에서 한 명이 나가면 양쪽이 로그인 화면으로 돌아갑니다. 서버는 같은 포트에서 다음 두 명을 기다립니다.

직접 접속을 명령행으로 시작할 수도 있습니다. 이 옵션은 자동으로 READY를 누르지 않습니다.

```powershell
Start-Process $coopExe -ArgumentList '-coopConnect 127.0.0.1 -coopPort 7777'
Start-Process $coopExe -ArgumentList '-coopConnect 127.0.0.1 -coopPort 7777'
# 서버를 종료할 때에는 위에서 시작한 해당 프로세스만 종료합니다.
# Stop-Process -Id $coopServer.Id
```

접속 대기는 최대 15초이며 실패하거나 취소한 후 다시 접속할 수 있습니다. IP는 IPv4 숫자 형식, 포트는 `1–65535`를 사용합니다. 외부 인터넷 접속·포트 포워딩·로그인 인증·진행 중 재접속은 지원 범위가 아닙니다. 현재 프로토콜은 **6**이며 이동과 전투의 최종 판정은 서버가 맡습니다. 구버전과는 호환되지 않으므로 서버와 두 클라이언트 모두 같은 새 빌드를 사용합니다.

macOS 터미널에서는 이 Windows 실행 파일을 실행할 수 없습니다. 아래 macOS Unity 명령은 소스 컴파일·규칙 확인용이며, Mac 실행 파일 제작과 LAN 플레이는 별도 검증해야 합니다.

### 전용 서버 자동 검사

개발 빌드의 `-coopDedicatedSmoke server|a|b`는 별도 서버와 두 클라이언트를 검사합니다. 세 프로세스에 같은 **새 임시 디렉터리**를 `-coopTestDir`로 전달합니다. 파일은 검사 진행 동기화 전용이며 게임 통신에는 사용하지 않습니다. 서버에는 `-coopServer`, 두 클라이언트에는 `-coopConnect 127.0.0.1`을 함께 지정하고 포트를 통일합니다. `-coopScenario loading`을 세 프로세스에 추가하면 로딩 중 퇴장·복구를, `-coopScenario timeout`은 서버의 실제 로딩 기한을 앞당겨 시간 초과·복구를 검사합니다.

Windows PowerShell 자동 검사 예시:

```powershell
$coopExe = Join-Path (Get-Location) 'TpsProject/Builds/CoopWindows/TPSCoop.exe'
$testRoot = Join-Path (Get-Location) ('TpsProject/Logs/Dedicated-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot | Out-Null
$testArgs = "-batchmode -nographics -coopPort 17888 -coopTestDir `"$testRoot`""
$serverTest = Start-Process $coopExe -ArgumentList "$testArgs -coopServer -coopDedicatedSmoke server -logFile `"$testRoot/server.log`"" -WindowStyle Hidden -PassThru
$clientA = Start-Process $coopExe -ArgumentList "$testArgs -coopConnect 127.0.0.1 -coopDedicatedSmoke a -logFile `"$testRoot/a.log`"" -WindowStyle Hidden -PassThru
$clientB = Start-Process $coopExe -ArgumentList "$testArgs -coopConnect 127.0.0.1 -coopDedicatedSmoke b -logFile `"$testRoot/b.log`"" -WindowStyle Hidden -PassThru
$serverTest.WaitForExit()
$clientA.WaitForExit()
$clientB.WaitForExit()
$serverTest.ExitCode, $clientA.ExitCode, $clientB.ExitCode
```

`-coopProbe invalid|version|protocol|full|busy|timeout|cancel|wait|survivor`는 입력 오류, 승인 버전/프로토콜 불일치, 정원/진행 중 거절, 접속 실패/취소, 대기 중 퇴장을 검사하는 개발 전용 실행 경로입니다. 프로브에는 `-coopConnect`를 추가하지 않습니다. `full`/`busy`는 각각 가득 찬 대기실/진행 중 서버가 필요하고, `timeout`은 서버가 없는 포트에서 실행합니다. `wait`와 `survivor`는 같은 빈 서버에 실행해 대기 중 준비·퇴장 상태를 검사합니다.

### 전용 서버 초기 구현 검증 기록 — 2026-10-19 (권한 전환 전)

- 환경: Windows, Unity `6000.6.3f1`. 전체 Unity C# 컴파일과 Windows 개발 실행 파일 빌드 성공. 엔진·패키지 버전은 변경하지 않았습니다.
- 전용 서버 + 클라이언트 2개: 준비 취소, 양쪽 준비 후 시작, 서버의 로컬 플레이어·카메라·입력·UI 부재, 이동 동기화, 클라이언트 사격·재장전, 서버 피해 판정, 스킬, 부활, 2웨이브 및 전멸 결과 유지 통과.
- 같은 서버 프로세스로 두 번째 경기 시작, 기록·스킬 초기화, 경기 중 퇴장 후 대기 복귀 통과. `127.0.0.1`과 서버 PC 자신의 LAN IPv4 주소 접속을 각각 검사했습니다. LAN 주소 자기 접속은 다른 PC의 방화벽·공유기 경로 검증을 대신하지 않습니다.
- 로딩 중 퇴장 및 로딩 기한 강제 만료 후 양쪽 로그인 복귀·서버 재수신 통과. Unity의 진행 중인 씬 로딩이 끝난 후 로그인으로 전환하도록 종료 순서를 보완했습니다.
- 잘못된 IP·포트, 정원 초과, 진행 중 참가, 승인 버전/NGO 프로토콜 불일치, 서버 미실행, 접속 취소, 대기 중 퇴장·준비 초기화 검사 통과. UDP 포트 중복 실행은 시작 실패 로그를 남기고 종료했습니다.
- 솔로 MainScene Play 회귀와 기존 전투 규칙 검사 통과. 최종 빌드의 실제 Relay 2프로세스 검사도 3개 웨이브·스킬·부활·전멸·종료까지 양쪽 종료 코드 0으로 통과했습니다. 직접 접속 대기실은 1280×720 렌더링으로 확인했습니다.
- Relay 최종 로그는 로컬 전용 `TpsProject/Logs/Dedicated-RelayHost7.log`, `Dedicated-RelayClient7.log`입니다. 최종 빌드의 포트 중복 실행은 `Dedicated-PortConflictFinal.log`와 종료 코드 1, 승인 버전 거절은 `Dedicated-VersionFinal.log`와 검사 종료 코드 0으로 확인했습니다.
- 최종 빌드·전용 서버 로그는 로컬 전용 `TpsProject/Logs/Dedicated-Build-7.log`, `Dedicated-LAN7-{server,a,b,full-probe,busy-probe}.log`, `Dedicated-Loading7-{server,a,b}.log`, `Dedicated-Timeout7-{server,a,b}.log`에 있습니다. 규칙·솔로 Play 로그는 `Dedicated-FinalRules.log`, `Dedicated-SoloBaseline.log`입니다. 접속 예외 검사는 `Dedicated-{Invalid,Timeout,Version,Protocol,Cancel,PortConflict,LobbyLeft,LobbyStay}.log`, 화면 검사는 `Dedicated-VisualFinal.log`에 기록했습니다. 화면 파일은 로컬 전용 `TpsProject/Builds/CoopWindows/CoopDirectLobby.png`입니다.
- 남은 수동 확인: 동일한 새 빌드 폴더 전체를 같은 공유기의 다른 Windows PC에 전달하고, 서버 PC의 LAN IPv4/UDP 포트로 접속하여 두 사람이 준비·사격·관전·퇴장·다음 경기를 확인합니다. Mac Play/빌드, 외부 인터넷 배포, 실제 네트워크 장애·지연·패킷 손실 검증은 수행하지 않았습니다.

### 기존 Relay 구성

- Netcode for GameObjects `2.13.3`, Multiplayer Services SDK `2.3.3`, Unity Transport를 사용합니다. 의존성의 실제 버전은 `Packages/packages-lock.json`으로 고정합니다.
- 프로젝트에 연결된 Unity Cloud에서 Authentication 익명 로그인, Lobby, Relay를 사용할 수 있어야 합니다. 다른 Cloud 프로젝트로 옮기면 해당 프로젝트의 서비스도 설정해야 합니다.
- `CoopSessionController`가 익명 인증, 비공개 2인 세션, 초대 코드, 방 잠금, 씬 로딩, 연결 종료를 관리합니다.
- `CoopMatchController`가 두 플레이어의 초기화 완료 후 전투를 시작하고 웨이브·처치 점수·전멸을 관리합니다.
- 플레이어 이동·충돌·회전·조준과 체력·탄약·재장전·명중·적 AI는 방장의 서버가 확정합니다. 내 캐릭터는 로컬 이동 예측과 서버 보정을 사용하고, 다른 캐릭터는 서버 위치를 보간합니다. 전용 서버와 동일한 입력 검증을 사용합니다.
- `CoopScene`과 네트워크 프리팹은 기존 모델·맵·무기 데이터를 재사용합니다. 솔로 씬과 플레이어 로직은 별도로 유지합니다.
- Editor의 UGS 프로필은 `coop-editor`, 실행 파일은 `coop-player`입니다. 같은 PC에서 여러 실행 파일을 시험할 때는 `-coopProfile host-test`와 `-coopProfile client-test`처럼 서로 다른 값을 지정합니다.

## 협동 이동 예측·서버 보정

- 클라이언트는 고정 0.02초마다 제어 세대·순번·이동 축·시점 yaw/pitch·달리기·조준·조작 활성 상태를 생성합니다. 30Hz 비신뢰 RPC에 최근 입력 최대 6개를 함께 보내 유실을 복구합니다. 위치·속도·클라이언트 계산 시간은 전송하지 않습니다.
- 서버는 소유자, 세대, 순번, 유한 수치와 범위를 확인하고 패킷 수신에 60회/초·순간 10회 예산을 적용합니다. 입력 대기열은 최대 8개이며, 서버 물리 단계당 최대 한 입력만 소비합니다. 대기열이 비면 마지막 상태를 유지하되, 밀린 시간을 소급 실행하지 않습니다. 최초 입력 두 개 또는 40ms 대기 후 처리를 시작합니다. 걷기 5.5m/s, 달리기 8m/s, 가속도 12와 대각선 정규화를 서버·예측의 공통 이동 함수로 계산합니다.
- 250ms 동안 유효 입력이 없으면 다음 물리 단계에서 수평 이동·달리기·조준을 해제합니다. 메뉴·포커스 상실은 중립 입력을 보내고 생존자의 중력은 유지합니다. 진단 로그는 플레이어별 5초 간격으로 제한하며 자동 추방하지 않습니다.
- `CoopOwnerTransform`과 네트워크 루트의 CharacterController는 서버 권한을 유지합니다. 원격 소유자에게만 별도의 로컬 충돌 바디를 만들고 캐릭터 모델·무기·카메라를 예측 위치에 표시합니다. 이 위치를 서버로 전송하거나 네트워크 루트에 쓰지 않습니다. 호스트는 서버 이동만 한 번 실행하고, 다른 플레이어는 기존 서버 Transform 보간을 사용합니다.
- 서버는 30Hz로 자신의 위치·회전·속도·중력·접지 상태와 마지막 소비 입력 순번을 소유자에게 보냅니다. 클라이언트는 확인된 입력을 지우고 서버 상태에서 미확인 입력을 다시 실행합니다. 역순 응답은 무시하며, 작은 시각 오차는 지수 보간으로 줄이고 2m를 넘는 오차는 즉시 보정합니다. 시각 보정 오프셋은 최대 0.5m입니다.
- 입력 기록은 최대 64개입니다. 서버 확인 순번이 500ms 동안 진행하지 않으면 추가 이동 예측을 멈추고 중립 입력을 보냅니다. 응답이 복구되면 서버 상태로 복귀합니다. Aiming·MoveSpeed·ControlEpoch는 서버만 쓰며 로컬 애니메이션에는 예측 이동 속도를 사용합니다. 사망·보상 진입·다음 웨이브·결과 전환은 세대와 입력 기록·보정 상태를 초기화하고, 부활은 서버 Teleport로 전파합니다.
- 시점 회전과 조준 카메라 전환은 즉시 로컬에 표시합니다. 서버는 승인한 이동 상태와 공유 카메라 계산·맵 충돌로 조준선·총구 방향을 결정합니다. 탄약·재장전·연사 간격과 벽 차단을 서버에서 판정하고 밀린 발사를 누적 실행하지 않습니다. 로컬 총구 연출·탄약 선행 표시, 아군 피해 제외·관통·흡혈·기록은 유지합니다.
- **내 이동은 다음 로컬 물리 단계부터 반응하지만 최종 위치와 명중은 서버 기준입니다.** 동적인 장애물, 다른 플레이어, 큰 지연·유실에서는 보정이 보일 수 있습니다. PhysX 충돌이 완전히 결정적이라는 가정은 하지 않습니다. 솔로 이동 코드와 엔진·패키지 버전은 이 작업에서 변경하지 않습니다.

개발 실행 파일의 전용 서버 검사에는 세 프로세스 모두 `-coopScenario authority`를 추가하면 됩니다. 기존 권한 검사에 이어 예측 검사를 실행합니다. 권한 검사 지형은 서버에만, 예측 검사 지형은 서버와 해당 클라이언트 양쪽에 일시 생성하며 씬·프리팹을 저장하지 않습니다. 실제 Relay 검사에서는 두 프로세스에 같은 새 디렉터리를 `-coopAuthorityDir <directory>`로 전달합니다. 기존 `-coopCodeFile`과 서로 다른 `-coopProfile`도 함께 지정합니다. `[Prediction] PASS`와 `[Authority] PASS`를 각 로그에서 확인합니다.

## 서버 기준 사격 지연 보상 — 프로토콜 6

- 발사 요청은 제어 세대·발사 순번·yaw/pitch·조준 상태에 더해 **이동 입력 순번과 화면을 표시한 서버 시각**을 전달합니다. 클라이언트 위치·발사 원점·피해량·명중 대상은 받지 않습니다.
- 적의 기존 몸통 캡슐을 서버의 0.02초 물리 단계에서 기록합니다. 적당 최대 64개 기록을 보관하고, 두 기록 사이의 위치를 보간해 과거 조준선과 탄도를 계산합니다. 살아 있는 적의 현재 콜라이더는 이 조회에서 제외합니다. 실제 Transform·NavMesh·물리 상태·체력은 과거로 되돌리지 않으며 피해는 현재 상태에 한 번만 적용합니다.
- 보상 시간은 수신 시 서버가 측정한 **RTT + 200ms, 최대 500ms**입니다. NaN·Infinity·음수·역순 시각·범위 밖 과거·50ms를 넘는 미래 요청을 거절합니다. 작은 미래 오차는 서버 현재 시각으로 제한합니다. 처리할 때도 전체 500ms 한도를 다시 검사합니다.
- 발사 원점은 요청의 이동 순번을 서버가 처리했을 때 저장한 위치·회전·총구입니다. 발사가 비신뢰 이동 입력보다 먼저 도착하면 최대 200ms 기다린 뒤, 해당 입력 기록이 없으면 발사를 취소하고 선행 탄약 표시를 정리합니다. 기록되지 않았거나 만료된 이동 위치로 임의 사격하지 않습니다. 제어 세대 전환은 발사 대기와 원점 기록을 초기화합니다.
- 원격 적의 위치 보간은 NGO의 LegacyLerp로 유지하되 추가 Lerp smoothing을 끕니다. 따라서 요청 시각은 `ServerTime - 1 tick`(설정된 보간 tick offset 포함)이며 별도의 알 수 없는 시각 지연을 추가하지 않습니다. 호스트는 현재 적의 콜라이더로 판정합니다.
- 기존 맵 벽과 총구 앞 장애물, 사망·전투 단계·재장전·탄약·연사·중복 요청 검사는 유지합니다. 관통탄의 두 번째 피해는 50%, 흡혈은 발사당 한 번이며 아군 피해를 제외합니다. 이미 죽거나 despawn된 적, 해당 시각에 기록이 없는 적은 과거 판정으로 맞히지 않습니다. 3m를 넘는 프레임 간 이동이나 100ms를 넘는 기록 공백은 이력을 초기화합니다.

이 구현은 현재 협동 적의 **몸통 캡슐**과 정적인 맵을 대상으로 합니다. 부위별 히트박스, 이동식 문·플랫폼의 과거 상태, 투사체 되감기는 포함하지 않습니다. 동적 장애물은 현재 물리 상태로 막습니다. 극단적인 지연·서버 프레임 정지·기록 누락에서는 보상을 포기하며, 명중 확정 메시지를 받는 통신 지연 자체가 없어지는 것은 아닙니다.

개발 전용 검사는 전용 서버 세 프로세스에 `-coopScenario lag`를 지정합니다. Relay 호스트·클라이언트에는 같은 새 디렉터리를 `-coopLagDir <directory>`로 전달하고 기존 `-coopCodeFile`, 서로 다른 `-coopProfile`을 함께 사용합니다. 서버/클라이언트의 `[Lag] PASS` 로그를 확인합니다. 기존 `authority` 검사는 서버 권한과 이동 예측 회귀용으로 유지합니다.

### 사격 지연 보상 검증 — 2026-10-19 / Windows / Unity 6000.6.3f1

| 구분 | 결과와 범위 |
| --- | --- |
| C# / Unity 전체 컴파일 | Unity 컴파일·NGO ILPP 통과. 별도 `dotnet build`는 실행하지 않음 |
| 규칙 검사 | RTT/최대 시간 한도, 미래·역순·NaN·Infinity 거절, 캡슐 옆면·평행·내부·반대 방향 교차, 기록 보간·범위·텔레포트/초기화 및 기존 전투 규칙 통과 |
| Editor Play | 솔로 MainScene 초기화·카메라·이동·탄약 소비·적 피해·스테이지 생성 통과 |
| Windows 실행 파일 | 프로토콜 6 개발 빌드 성공. Dedicated Server 모듈 빌드는 아님 |
| 사격 보상 | 전용 서버 1개+클라이언트 2개와 실제 UGS Relay 호스트+클라이언트에서 각각 13항목 통과. 100ms 늦게 보낸 발사는 과거 위치에서 명중, 현재 시각을 요청한 대조 발사는 빗나감 확인 |
| 입력과 사격 순서 | 이동 중 발사 원점의 서버 입력 기록 일치, 80ms 늦춘 이동 입력보다 먼저 도착한 발사의 대기·처리, 없는 입력의 대기 만료·탄약 표시 정리 통과 |
| 전투·검증 | 벽·총구 앞 벽 차단, 과거 캡슐 관통 50% 피해·발사당 흡혈 1회, 중복 요청 1회 처리, 너무 오래된/미래/NaN 시각·이전 세대 거절, 현재 죽은 적의 피해 제외, 실제 적 Transform 비변경 확인 |
| 기존 회귀 | 전용 서버 권한 20항목·이동 예측 7항목, 사격·재장전·스킬·부활·전멸·동일 서버 프로세스의 다음 경기·퇴장 정리 통과 |
| Relay 전체 경기 | 보상 검사 뒤 3개 웨이브·자동 보상 선택·7종 스킬·아군 피해 제외·부활·전멸·기록 동기화·로그인 복귀 통과. 호스트와 클라이언트 종료 코드 0 |
| 호환성 | 승인 식별자·NGO 프로토콜 불일치 접속 거절 통과 |

로그는 이 PC의 Git 제외 파일입니다: `TpsProject/Logs/Lag-Build3.log`, `Lag-Rules3.log`, `Lag-SoloPlay.log`, `Lag-Direct3-{server,a,b}.log`, `LagRelay3-{host,client}.log`, `Lag-Authority2-{server,a,b}.log`, `Lag-{version,protocol}.log`. 기존 API·개발 빌드 전처리 관련 경고는 남아 있고 컴파일 오류는 없습니다.

자동 검사는 적 AI를 멈추고 표적을 횡이동시키며 **클라이언트 코드에서 요청 전송을 지연**합니다. 실제 네트워크에 지연·유실을 주입한 결과와 구분합니다. 현재 시각 대조 검사만 테스트 파일로 서버 시각을 전달하며, 실제 발사 경로는 NGO 동기화 시각과 RPC를 사용합니다. 실제 두 PC LAN/인터넷에서 빠르게 횡이동하는 적·모서리·연속 사격의 체감과 네트워크 지터·유실, macOS Play/빌드는 별도 수동 확인이 필요합니다. 기존 씬·프리팹·GUID와 미커밋 변경을 보존했으며 커밋·push는 수행하지 않았습니다.

### 이전 이동 예측 검증 기록 — 2026-10-19 / 프로토콜 5

환경: **Windows / Unity 6000.6.3f1**. 엔진·패키지, 기존 씬·프리팹·GUID는 변경하지 않았습니다. 새 이동/예측/검사 스크립트에는 `.meta`를 함께 추가했습니다.

| 구분 | 결과와 범위 |
| --- | --- |
| C# / Unity 전체 컴파일 | Unity 컴파일·NGO ILPP와 기존 협동/적 전투 규칙 검사 통과. 별도 `dotnet build`는 실행하지 않음 |
| Editor Play | 솔로 MainScene 초기화·카메라·이동 컴포넌트·탄약 소비·적 피해·스테이지 생성 통과 |
| Windows 실행 파일 | 프로토콜 5 개발 빌드 성공. Dedicated Server 모듈 빌드는 아님 |
| 전용 서버 | 서버 1개·클라이언트 2개에서 기존 권한 20항목과 예측 7항목 통과. 이동·사격·재장전·스킬·부활·전멸·같은 서버 프로세스의 두 번째 경기·퇴장 정리 통과 |
| Relay | 실제 UGS Relay 호스트·클라이언트에서 권한 20항목과 예측 7항목, 3개 웨이브·재장전·7종 스킬·부활·전멸·로그인 복귀 통과. 호스트는 예측 바디 없이 서버 이동만 사용. D3D11 렌더링을 켜고 캐릭터·무기·카메라 화면 캡처 확인 |
| 즉시 반응·유실 | 입력과 서버 응답에 각각 100ms 대기 주입, 입력 패킷 매 3번째 폐기. 서버 루트가 정지한 최초 약 65ms 동안 예측 위치는 0.029–0.048m 이동. 정지 후 수렴, 미확인 입력 재실행, 역순 응답 무시 확인 |
| 충돌·보정·복구 | 양쪽에 같은 벽/경사면을 생성해 예측 벽 통과 방지·경사면 이동·서버 위치 수렴 확인. 3m/0.2m 로컬 오차 보정, 서버 응답 중단 500ms 후 예측 정지와 응답 재개 복구, 세대 전환 후 이전 입력/응답 무효 확인 |
| 복구·호환성 | 로딩 중 단절 후 대기 복귀, 승인 식별자·NGO 프로토콜 불일치 접속 거절 통과 |

로그는 이 PC의 Git 제외 파일입니다: `TpsProject/Logs/Prediction-Build3.log`, `Prediction-Rules2.log`, `Prediction-SoloPlay.log`, `Prediction-Direct3-{server,a,b}.log`, `PredRelay3-{host,client}.log`, `Prediction-Loading3-{server,a,b}.log`, `Prediction-{version,protocol}.log`. 현재 렌더링 캡처는 `TpsProject/Builds/CoopWindows/CoopHost.png`, `CoopClient.png`입니다. 기존 API/개발 빌드 전처리 지시문 관련 경고는 남아 있으며 컴파일 오류는 없습니다.

지연·유실은 **개발 빌드 내부의 입력/응답 전달 지연·폐기**로 주입했습니다. 실제 UDP 네트워크 장애나 RTT 측정 결과가 아닙니다. 검사 중 적 AI를 멈추고 입력·처치를 제어하므로, 두 사람이 조작한 결과와 구분합니다. 이 프로토콜 5 기록에는 사격 지연 보상 검사가 포함되지 않습니다.

### 이전 서버 권한 검증 기록 — 2026-10-19 / 프로토콜 4

환경은 **Windows / Unity 6000.6.3f1**입니다. 테스트 중 씬·프리팹은 재생성하지 않았으며, 새 C# 파일에만 새 `.meta`를 추가했습니다.

| 구분 | 결과와 범위 |
| --- | --- |
| C# / Unity 전체 컴파일 | Unity 컴파일·NGO ILPP 통과. 별도 `dotnet build`는 실행하지 않음 |
| 규칙 검사 | 입력 각도·유한 수치·순번 순환·60Hz/10회 예산, 기존 발사·적 전투 규칙 통과 |
| Editor Play | 솔로 MainScene 초기화·카메라·이동 컴포넌트·탄약 소비·적 피해·스테이지 생성 통과 |
| Windows 빌드 | 프로토콜 4 개발 실행 파일 빌드 성공. Dedicated Server 모듈 빌드는 아님 |
| 전용 서버 권한 | 실제 서버 1개·클라이언트 2개로 20항목 통과. 걷기·대각선·조준 5.5m/s, 달리기 8m/s, 회전, 벽·경사면 충돌 확인 |
| 잘못된 입력 | 실제 RPC로 NaN·Infinity·축/각도 범위 초과·중복·역순·이전 세대 거절, 과다 전송 시 속도 불변 확인. 다른 소유자 RPC 호출은 NGO 소유권 검사에서 거절 |
| 입력 중단·위치 조작 | 유효 입력 중단 후 250ms+물리 한 단계 이내 정지, 중립 입력 정지, 클라이언트 위치 강제 변경의 서버 비반영 확인 |
| 발사 | 이동 입력 없이 최신 발사 시점으로 서버 위치 기준 명중, 벽 차단, 몰린 요청의 1회 처리, 이전 세대·잘못된 발사 무효 확인. 20개 요청의 수신 한도 초과 거절 후 선행 탄약 표시 정리 확인 |
| 전용 서버 전체 경기 | 준비 취소·정원/진행 중 참가 거절·로컬 서버 카메라/입력/UI 부재·이동·사격·재장전·스킬·부활·전멸 결과 유지 통과. 사망·보상·다음 웨이브 제어 세대 갱신 및 같은 프로세스의 두 번째 경기·기록 초기화·퇴장 복구 통과 |
| 실제 Relay 실행 파일 | 서로 다른 UGS 프로필의 호스트·클라이언트에서 같은 권한 20항목 통과. 3개 웨이브, 30초 보상 자동 선택, 재장전·아군 피해 제외·7종 스킬·관통/벽 차단·흡혈·부활·전멸·기록 동기화·로그인 복귀까지 양쪽 종료 코드 0 |
| 복구·호환성 | 로딩 중 단절, 서버 로딩 기한 강제 만료 후 복구, 승인 식별자·NGO 프로토콜 불일치 접속 거절 통과 |

현재 로그는 이 PC에만 있는 Git 제외 파일입니다. `TpsProject/Logs/Authority-Build6.log`, `Authority-Rules2.log`, `Authority-SoloPlay.log`, `Authority-Direct6-{server,a,b}.log`, `AuthRelay6-{host,client}.log`, `Authority-Full4-{server,a,b,full-probe,busy-probe}.log`, `Authority-Loading3-{server,a,b}.log`, `Authority-Timeout3-{server,a,b}.log`, `Authority-version-3.log`, `Authority-protocol-3.log`에서 결과를 확인할 수 있습니다. 권한 세부 항목은 서버 로그의 `[Authority] PASS`에 기록합니다.

이전 자동 검사는 적 AI를 멈추고 입력·표적·처치를 제어했습니다. 입력 전송 중단은 **모의 유실 검사**이며, 로딩 기한 단축은 **복구 경로 검사**입니다. 이 프로토콜 4 기록에는 이동 예측·지연 주입 검사가 포함되지 않습니다.

## 빌드와 검증 명령

명령은 저장소 루트에서 실행합니다. 먼저 실행 중인 Unity Editor를 종료합니다. 로그와 빌드 결과는 Git에 포함하지 않습니다.

### Windows PowerShell

```powershell
$env:UNITY_EDITOR = Join-Path $env:ProgramFiles 'Unity/Hub/Editor/6000.6.3f1/Editor/Unity.exe'
$coopProject = Join-Path (Get-Location) 'TpsProject'

# 전체 컴파일과 발사 규칙·기존 적 전투 회귀 검사
$coopProcess = Start-Process $env:UNITY_EDITOR -ArgumentList "-batchmode -nographics -quit -projectPath `"$coopProject`" -executeMethod CoopRulesChecks.RunBatch -logFile `"$coopProject/Logs/CoopRulesChecks.log`"" -WindowStyle Hidden -PassThru
$coopProcess.WaitForExit()
$coopProcess.ExitCode

# Windows 개발 빌드: TpsProject/Builds/CoopWindows/TPSCoop.exe
$coopProcess = Start-Process $env:UNITY_EDITOR -ArgumentList "-batchmode -nographics -quit -projectPath `"$coopProject`" -executeMethod CoopSceneSetup.BuildWindows -logFile `"$coopProject/Logs/CoopWindowsBuild.log`"" -WindowStyle Hidden -PassThru
$coopProcess.WaitForExit()
$coopProcess.ExitCode
```

Unity 메뉴 **Tools → Coop → Build Scene And Prefabs**는 협동 씬·프리팹을 원본 솔로 씬에서 다시 생성합니다. 협동 에셋에 수동 수정이 있다면 먼저 보존해야 합니다. 기존 에셋의 GUID는 유지됩니다.

추가 배치 진입점:

| 진입점 | 범위 | 옵션 |
| --- | --- | --- |
| `CoopBaselineChecks.RunBatch` | 기존 MainScene Play 초기화·사격·적 피해 | `-quit` 생략 |
| `CombatRecordRegression.RunBatch` | 기여·킬 집계, 스킬 후보, Tab 입력·가림·포커스·사망, 720p/1080p 화면 | `-quit`, `-nographics` 생략 |
| `SkillPlayRegression.RunBatch` | 실제 솔로 카드 클릭·웨이브 전환·사망 취소·근접 보상 | `-quit` 생략, 임시 `Assets/SkillPlayBootstrap.unity`와 `.meta` 생성 |
| `CoopRelayChecks.RunBatch` | 실제 UGS 인증·Relay 방 생성·코드 발급·종료 | `-quit` 생략, 인터넷 필요 |
| `EnemySpawnRegression.RunBatch` | 기존 적 배치·NavMesh·스테이지 설정 | `-quit` 생략 |
| `UIInputRegression.RunBatch` | 기존 버튼·입력창·일시정지 UI 입력 | `-quit` 생략 |
| `PlayerWeaponsRegression.RunBatch` | 기존 무기·재장전·근접·렌더링 | `-quit`, `-nographics` 생략 |

### macOS 터미널

macOS에서는 동일한 Unity 버전으로 컴파일·규칙 검사를 수행합니다. 이 명령은 Windows 실행 파일 검증을 대신하지 않습니다.

```bash
export UNITY_EDITOR='/Applications/Unity/Hub/Editor/6000.6.3f1/Unity.app/Contents/MacOS/Unity'
"$UNITY_EDITOR" -batchmode -nographics -quit \
  -projectPath "$PWD/TpsProject" \
  -executeMethod CoopRulesChecks.RunBatch \
  -logFile "$PWD/TpsProject/Logs/CoopRulesChecks-Mac.log"
```

## 자동 2프로세스 테스트

개발 빌드에서만 `-coopSmoke host` / `-coopSmoke client`를 지원합니다. 두 실행 파일은 localhost 포트 17877에 연결하고 이동·카메라 분리·클라이언트 발사·재장전·팀 피해 방지·K/D/A·스킬 효과·웨이브·부활·전멸·종료를 검사한 뒤 종료합니다. 1웨이브는 둘 다 선택, 2웨이브는 한 명 시간 초과, 3웨이브는 둘 다 30초 시간 초과를 검사합니다. 테스트는 RPC를 호출하고 적 처치를 유도하므로 실제 사람 두 명의 플레이 검증과 구분합니다.

두 프로세스 모두에 `-coopDisconnectDuringSelection host` 또는 `-coopDisconnectDuringSelection client`를 추가하면 지정한 역할이 스킬 선택 중 나갔을 때 양쪽의 UI·씬·시간 상태가 정리되는지 별도로 검사합니다.

실제 Relay를 경유하려면 두 프로세스에 같은 **존재하지 않는 임시 파일 경로**를 `-coopCodeFile`로 전달하고 서로 다른 `-coopProfile`을 지정합니다. 방장은 코드 파일을 원자적으로 만들고, 참가자는 그 코드를 읽어 참가합니다. 성공 후 코드는 삭제합니다. 이 파일은 자동 검사 전용이며, 일반 플레이어는 화면의 코드를 직접 전달합니다.

검증 결과와 남은 수동 확인 항목은 아래에 기록합니다. `Logs/`의 로그는 해당 PC에만 존재합니다.

## 이전 검증 기록 — 2026-10-06

마지막 검증: **2026-10-06 / Windows / Unity 6000.6.3f1**. macOS에서는 실행하지 않았습니다.

| 구분 | 결과와 범위 |
| --- | --- |
| C# 컴파일 | Unity 컴파일 파이프라인에서 통과. 별도 `dotnet build`는 실행하지 않음 |
| Unity 전체 컴파일 | ILPP 포함 통과. 기존 ILPP 실행 실패는 재현되지 않음 |
| 솔로 Play | MainScene 초기화, 카메라·이동 컴포넌트, 탄약 소비, 적 피해, 스테이지 생성 통과 |
| 기존 회귀 | 적 전투·생성, 무기·재장전·근접·렌더링, UI 버튼·입력창·일시정지 입력 검사 통과 |
| Windows 실행 파일 빌드 | 개발 빌드 성공. `TpsProject/Builds/CoopWindows/TPSCoop.exe` |
| 협동 실행 파일 | 서로 다른 인증 프로필의 두 프로세스에서 접속, 카메라·입력 분리, 이동 전파, 소총 명중·재장전·아군 피해 방지 통과 |
| 웨이브·종료 | 3개 웨이브 완료, 처치 점수 중복 방지, 사망·다음 웨이브 부활, 전멸, 세션 정리·로그인 화면 복귀 통과 |
| Tab 기록창 | 실제 Tab 유지·해제, Esc·포커스 전환, 선택 카드 차단, 결과 화면, 새 판 초기화 통과. 720p/1080p 전체 스킬 목록 렌더 확인 |
| 개인 K/D/A | 마지막 타격, 회복 전 기여 유지, 사망자의 기여, 중복 사망 방지, 양쪽 기록 일치 통과 |
| 협동 스킬 | 7종 효과, 최대 레벨·후보 제한, 관통·벽 차단·발사당 흡혈, 강화 체력 부활·탄약 보급 1회 적용 통과 |
| 선택 동기화 | 둘 다 조기 선택, 한 명·두 명 30초 시간 초과, 중복·이전 회차·잘못된 인덱스·기한 초과 요청 검사 통과 |
| 선택 중 퇴장 | 실제 Relay에서 방장·참가자 각각 나가기 후 양쪽 스킬 UI·로컬 플레이어·시간 상태·로그인 화면 정리 통과 |
| 실제 Relay | 현재 Cloud 프로젝트에서 익명 인증·초대 코드 발급·참가 성공. 같은 Windows PC의 두 프로세스로 실제 Relay 경유 검사 통과 |
| 서로 다른 네트워크의 PC 두 대 | 미실행. 별도 두 PC와 각 네트워크에서 사람이 조작하는 검증 환경이 필요함 |

협동 자동 검사는 적 AI를 일시 정지하고 처치를 유도하는 통제된 검사입니다. 사람 두 명의 실제 전투 조작이나 인터넷 지연·손실 상황을 대신하지 않습니다. 발사 요청 검증과 잘못된 코드·정원 초과·시작된 방 오류 분류는 규칙 검사도 포함하며, 모든 서비스 오류를 실제 서버에서 강제로 발생시키지는 않았습니다. 기존 API 사용 중단 경고와 일부 사용하지 않는 후처리 셰이더 경고는 남아 있습니다.

최종 로그는 **이 PC의 Git 제외 파일**입니다: `TpsProject/Logs/TabSkills-Play.log`, `TabSkills-SkillPlay.log`, `TabSkills-WindowsBuild.log`, `TabSkills-Final-Host.log`, `TabSkills-Final-Client.log`, `TabSkills-Disconnect-host-Host.log`, `TabSkills-Disconnect-host-Client.log`, `TabSkills-Disconnect-client-Host.log`, `TabSkills-Disconnect-client-Client.log`가 모두 `TpsProject/Logs/`에 있습니다. 기존 회귀 결과도 같은 폴더의 `TabSkills-*Regression.log`, `TabSkills-CoopBaselineChecks.log`, `TabSkills-CoopRules.log`에 기록합니다. 협동 경로는 기존 점수 저장 API를 호출하지 않습니다.

화면 검증 출력은 `TpsProject/Logs/TabRecord-720.png`, `TabRecord-1080.png`와 `TpsProject/Builds/CoopWindows/CoopRecordSkills.png`, `CoopRecordEmpty.png`, `CoopSkills.png`, `CoopClientRecord.png`입니다. 빌드 폴더의 PNG는 테스트 화면이므로 배포에 필수인 파일은 아닙니다. 솔로 Play 회귀의 빠른 웨이브 테스트는 시작 무적을 0으로 설정해 사망 시나리오를 실제로 실행하며, 피해 숫자 UI의 씬 종료 시 삭제된 객체 참조도 보완했습니다.

다음 작업은 `TpsProject/Builds/CoopWindows/` 폴더 전체를 서로 다른 네트워크의 Windows PC 두 대에 전달하여 방장 역할을 바꿔 각각 3개 웨이브를 플레이하는 것입니다. 이어서 대기 중 퇴장·재참가, 진행 중 양쪽 강제 종료·네트워크 단절, 실패 후 새 방 참가, 관전 시점과 실제 조작감을 확인해야 합니다.
