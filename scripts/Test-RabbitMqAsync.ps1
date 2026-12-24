$ErrorActionPreference = "Stop"

$thuMucGoc = Split-Path -Parent $PSScriptRoot
Push-Location $thuMucGoc
try {
    $tepMoiTruong = Join-Path $thuMucGoc ".env"
    if (-not (Test-Path $tepMoiTruong)) {
        throw "Khong tim thay file .env. Hay tao tu .env.example."
    }

    $envValues = @{}
    foreach ($line in Get-Content $tepMoiTruong) {
        if ($line -match '^\s*([^#=]+?)\s*=\s*(.*?)\s*$') {
            $envValues[$Matches[1]] = $Matches[2]
        }
    }

    if (-not $envValues.RABBITMQ_DEFAULT_USER -or -not $envValues.RABBITMQ_DEFAULT_PASS) {
        throw "File .env can co RABBITMQ_DEFAULT_USER va RABBITMQ_DEFAULT_PASS."
    }

    $env:RabbitMq__UserName = $envValues.RABBITMQ_DEFAULT_USER
    $env:RabbitMq__Password = $envValues.RABBITMQ_DEFAULT_PASS

    Write-Host "1. Khoi dong RabbitMQ bang Docker Compose..."
    docker compose up -d rabbitmq
    if ($LASTEXITCODE -ne 0) {
        throw "Khong the khoi dong RabbitMQ."
    }

    Write-Host "2. Kiem tra RabbitMQ san sang..."
    $ready = $false
    for ($attempt = 1; $attempt -le 30; $attempt++) {
        docker exec bulk-notification-rabbitmq rabbitmq-diagnostics -q ping *> $null
        if ($LASTEXITCODE -eq 0) {
            $ready = $true
            break
        }
        Start-Sleep -Seconds 2
    }
    if (-not $ready) {
        throw "RabbitMQ chua san sang sau 60 giay."
    }

    Write-Host "RabbitMQ da san sang."
    Write-Host "3. Mo 2 terminal rieng va chay cac lenh sau:"
    Write-Host "   Worker 1: dotnet run --project src\Notification.Worker\Notification.Worker.csproj"
    Write-Host "   Worker 2: dotnet run --project src\Notification.Worker\Notification.Worker.csproj"
    Write-Host "   API: .\scripts\Start-NotificationApi.ps1"
    Write-Host "4. Tao chien dich va bat dau qua POST /api/campaigns/{id}/start."
    Write-Host "5. Quan sat status: Processing khi worker dang xu ly, Completed sau khi tat ca Delivery hoan tat."
    Write-Host "6. De kiem tra worker ngung dot ngot: dung mot worker trong luc no dang delay 500ms."
    Write-Host "   Ung vien unacked se duoc RabbitMQ giao lai khi ket noi worker bi dong."
}
finally {
    Pop-Location
}
