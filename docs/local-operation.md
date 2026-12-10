# 로컬 실행과 작업자 관리

## 실행 환경 준비

1. Windows에서 솔루션을 빌드합니다. 미리 준비한 로컬 시험용 SQL Server 데이터베이스와 마이그레이션을 실행할 권한이 필요합니다.
2. `Server`, `Collector`, `Dashboard`의 각 `.env.example`을 빌드된 실행 파일 옆에 `.env`로 복사합니다. DB 연결 문자열은 Server에 입력합니다. Collector와 Dashboard에는 각 클라이언트 키와 HTTPS 주소를 입력하고, Server의 해당 키 설정과 맞춥니다.
3. 아래 로컬 HTTPS 바인딩을 준비합니다. 인증서에 포함된 이름으로 접속합니다. 같은 PC에서 실행하는 경우 `SERVER_URL`은 `https://+:5443/`, 두 클라이언트의 `SERVER_BASE_URL`은 `https://localhost:5443/`로 설정합니다.
4. 저장소 루트에서 마이그레이션을 실행합니다. 고장 기록과 알람 확인을 시연하려면 아래 절차로 작업자를 한 명 이상 추가합니다.

```powershell
& ./src/Server/bin/Debug/net48/Server.exe migrate
if ($LASTEXITCODE -ne 0) { throw "Database migration failed." }
```

마이그레이션 후 각 프로그램을 별도 PowerShell 창에서 아래 순서로 실행합니다. Simulator는 `READY`를 출력한 뒤 준비됩니다.

| 순서 | 실행 파일 |
|---|---|
| 1 | `src/Simulator/bin/Debug/net48/Simulator.exe` |
| 2 | `src/Server/bin/Debug/net48/Server.exe` |
| 3 | `src/Collector/bin/Debug/net48/Collector.exe` |
| 4 | `src/Dashboard/bin/Debug/net48/Dashboard.exe` |

시작 오류는 실행 파일 옆의 로그 폴더와 콘솔을 확인합니다. Server에 `LOG_DIRECTORY`를 지정했다면 해당 경로를 확인합니다. 수집을 마칠 때는 Collector에서 Ctrl+C를 눌러 남은 전송을 정리한 뒤 Server 콘솔에서 Enter를 누릅니다.

## 로컬 HTTPS 바인딩

Server는 OWIN의 HTTP.sys HTTPS 바인딩을 사용합니다. 포트 5443에 기존 바인딩이 있는지 먼저 확인하고, 이미 준비했다면 해당 인증서가 접속 주소와 맞는지 확인합니다.

```powershell
netsh http show sslcert ipport=0.0.0.0:5443
netsh http show urlacl url=https://+:5443/
```

바인딩과 URL 예약이 없는 개발 PC에서는 관리자 PowerShell에서 다음을 실행합니다. Server를 실행하는 계정이 다르면 `user`에 해당 계정을 지정합니다.

```powershell
$cert = New-SelfSignedCertificate -DnsName 'localhost' -CertStoreLocation 'Cert:\LocalMachine\My'
$certFile = Join-Path $env:TEMP ("minimes-" + $cert.Thumbprint + ".cer")
Export-Certificate -Cert $cert -FilePath $certFile | Out-Null
Import-Certificate -FilePath $certFile -CertStoreLocation 'Cert:\LocalMachine\Root' | Out-Null
$appId = "{$([guid]::NewGuid())}"
netsh http add sslcert ipport=0.0.0.0:5443 certhash=$($cert.Thumbprint) appid="$appId"
netsh http add urlacl url=https://+:5443/ user="$env:USERDOMAIN\$env:USERNAME"
```

## 작업자 추가 및 비활성화

마이그레이션을 마친 데이터베이스에 관리 권한으로 접속한 뒤, 작업자를 추가합니다. 화면에 표시할 이름은 최대 100자입니다.

```sql
INSERT INTO dbo.APP_USER (Name, IsActive)
OUTPUT INSERTED.UserId, INSERTED.Name
VALUES (N'작업자 A', 1);
```

작업자를 비활성화할 때는 먼저 ID와 이름을 조회해 대상 행을 확인합니다. 아래 `@UserId`는 그 조회에서 확인한 값으로 설정합니다.

```sql
SELECT UserId, Name, IsActive
FROM dbo.APP_USER
ORDER BY UserId;

DECLARE @UserId int = NULL; -- 확인한 UserId를 입력
UPDATE dbo.APP_USER
SET IsActive = 0
OUTPUT INSERTED.UserId, INSERTED.Name, INSERTED.IsActive
WHERE UserId = @UserId AND IsActive = 1;
```

Dashboard의 작업자 목록을 다시 불러오면 활성 작업자만 표시됩니다. 알람 확인과 고장 전환 이력은 같은 작업자 ID를 참조하므로 비활성화 이후에도 이름을 조회할 수 있습니다.
