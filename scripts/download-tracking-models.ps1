param(
    [string]$Destination = (Join-Path $PSScriptRoot '..\src\CognitiveLoad.TrackingAgent\models')
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $Destination | Out-Null

$models = @(
    @{
        Name = 'face_detection_yunet_2023mar.onnx'
        Url = 'https://raw.githubusercontent.com/opencv/opencv_zoo/47534e27c9851bb1128ccc0102f1145e27f23f98/models/face_detection_yunet/face_detection_yunet_2023mar.onnx'
        Sha256 = '8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4'
    },
    @{
        Name = 'resnet18_gaze.onnx'
        Url = 'https://github.com/yakhyo/gaze-estimation/releases/download/weights/resnet18_gaze.onnx'
        Sha256 = '404fec1efd07ff49f981e47f461c20c2627119e465ec441bbd1c067d3f16e657'
    },
    @{
        Name = 'mobileone_s0_gaze.onnx'
        Url = 'https://github.com/yakhyo/gaze-estimation/releases/download/weights/mobileone_s0_gaze.onnx'
        Sha256 = '8b4fdc4e3da44733c9a82e7776b411e4a39f94e8e285aee0fc85a548a55f7d9f'
    }
)

foreach ($model in $models) {
    $target = Join-Path $Destination $model.Name
    Invoke-WebRequest -Uri $model.Url -OutFile $target
    $actual = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $model.Sha256) {
        Remove-Item -LiteralPath $target
        throw "Checksum mismatch for $($model.Name). Expected $($model.Sha256), got $actual."
    }
    Write-Host "Verified $($model.Name): $actual"
}
