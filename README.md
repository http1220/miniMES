# miniMES Edge

miniMES Edge는 Modbus TCP 시뮬레이터 5대의 온도·진동·상태를 수집하는 .NET Framework 4.8 기반 WinForms 프로젝트입니다. 설비 감시, 알람 확인, 고장 등록·조치 이력, 기간별 MTBF·MTTR과 시스템 가용도 조회를 제공합니다.

## 구성과 설계

| 프로젝트 | 역할 |
|---|---|
| Simulator | 설비 5대와 응답 지연·연결 끊김·예외 응답 등을 재현합니다. |
| Collector | 설비별 비동기 루프로 읽고 판정한 뒤, 샘플과 알람을 별도 큐로 Server에 보냅니다. |
| Server | HTTPS API에서 쓰기 요청을 처리하고, SQL Server 커밋 뒤 저장 결과를 응답합니다. 조회 API와 수집기 생존 상태도 제공합니다. |
| Dashboard | 최신 설비 상태와 장애 원인, 알람, 고장 이력, 기간별 지표를 표시합니다. |

DB 연결이 끊겨도 Collector는 폴링을 계속합니다. 저장 확인을 받은 항목을 버퍼에서 제거하며, 같은 묶음이 다시 들어오면 DB에서 중복 반영을 막습니다. 샘플 버퍼가 가득 차면 오래된 샘플부터 버리고 폐기 건수를 기록합니다. Dashboard에서 수집 공백과 미종결 고장 건수를 지표와 함께 확인할 수 있습니다.

고장 원인 분류는 ISO 14224 고장 메커니즘 분류를 참고해 기계·재료·계측·전기·외부 영향·기타의 여섯 가지로 단순화했습니다.

설계 근거와 검토한 대안은 [아키텍처 결정 기록](docs/adr/README.md)에 있습니다. [수집기 동시성](docs/adr/0015-collector-concurrency.md), [저장 실패 처리](docs/adr/0006-store-failure-handling.md), [수집 공백 계산](docs/adr/0008-uptime-gap-calculation.md)을 참고하세요.

## 빌드와 실행

Windows에서 .NET SDK 10과 .NET Framework 4.8 개발 도구를 준비합니다.

```powershell
dotnet build MiniMesEdge.slnx
dotnet test test/UnitTests/UnitTests.csproj
```

SQL Server 설정, HTTPS 바인딩, 마이그레이션 및 기동 순서는 [로컬 실행과 작업자 관리](docs/local-operation.md)를 참고하세요. 시뮬레이터 명령은 [Simulator README](src/Simulator/README.md)에 있습니다.

## 검증

| 시나리오 | 관측 결과 |
|---|---|
| 설비 한 대 응답 지연·연결 끊김·DB 단절 | 각 30초 동안 Dashboard의 최대 UI 실행 간격은 각각 131ms, 134ms, 138ms였습니다. 기준은 500ms 이내입니다. |
| 응답을 받지 못한 알람 묶음 재전송 | 발생→해제→발생 묶음이 첫 요청의 타임아웃 뒤 커밋됐습니다. 재전송 후에도 이벤트는 3건이고 두 번째 발생에 해당하는 활성 알람은 1건이었습니다. |
| 수집기 정지 | 마지막 heartbeat 이후 10.304~10.358초 사이에 화면에 정지 표시가 나타났습니다. 같은 정지 구간의 저장 데이터 간격과 조회 API 공백은 모두 68.973초였습니다. |

측정값은 로컬 시험 환경 기준입니다. 실제 다른 네트워크와 Collector PC만의 시계 변경은 검증 범위에 포함하지 않았습니다. [네트워크 검증 범위](docs/adr/0013-network-verification-limit.md)를 참고하세요.

단위 시험은 Windows CI에서 실행합니다. 통합 시험은 시나리오에 따라 시뮬레이터, 시험용 SQL Server, HTTPS 바인딩 및 Toxiproxy를 사용합니다. [DB 장애 주입 시험](docs/fault-injection.md)에 준비 및 실행 방법이 있습니다.

## AI 사용 범위

Claude와 Codex를 요구사항과 설계 대안 정리, 코드·테스트 작성, 변경 검토와 실패 원인 분석에 사용했습니다. 사용자가 범위와 설계 결정을 확정하고, Windows 수동 시험으로 화면 표시와 장애 복구를 확인했습니다. PR 템플릿에는 AI 리뷰 지적의 반영 여부와 시험 결과를 기록하는 항목을 두었습니다.
