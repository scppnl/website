<#
.SYNOPSIS
Issues a new Gmail refresh token for one API's sender mailbox and stores it in Secret Manager.

.DESCRIPTION
Replaces the manual OAuth Playground flow. It needs a Web application OAuth client in the Internal "De Wildert / P&P APIs"
app, with http://localhost:<Port> (default 8765, no trailing slash) as an authorized redirect URI.

The script opens Google's consent page for the API's mailbox, catches the redirect on localhost, exchanges the code, checks
that only the gmail.send scope was granted, and adds the JSON {client_id, client_secret, refresh_token} as a new version of
the API's secret. Nothing is written to disk and the refresh token is never printed. It then updates the Cloud Run service
so a new revision reads the new version (the From setting is set to the same value Terraform holds, so no drift).

Run `gcloud auth login` first with an account that may add secret versions and update the service.

.EXAMPLE
./Set-GmailOAuthCredential.ps1 -Api booking

.EXAMPLE
./Set-GmailOAuthCredential.ps1 -Api contact -ClientId <id>
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('booking', 'contact', 'access')]
    [string]$Api,

    # Prompted for when left out. The secret is read without echo.
    [string]$ClientId,
    [securestring]$ClientSecret,

    [string]$Project = 'websites-514515',
    [string]$Region = 'europe-west4',
    [int]$Port = 8765,

    # Print the consent link instead of opening a browser.
    [switch]$NoBrowser,

    # Upload the secret version only; do not touch the Cloud Run service.
    [switch]$SkipRevision,

    # Only for tests.
    [string]$TokenEndpoint = 'https://oauth2.googleapis.com/token'
)

$ErrorActionPreference = 'Stop'

# Secret, service and sender mailbox of each API, as in infra/production/apis.tf.
$apis = @{
    booking = @{ Secret = 'booking-gmail-oauth'; Service = 'booking-api'; Mailbox = 'noreply@blokhutdewildert.nl'; FromSetting = 'BookingEmail__From' }
    contact = @{ Secret = 'contact-gmail-oauth'; Service = 'contact-api'; Mailbox = 'noreply@scpp.nl'; FromSetting = 'ContactEmail__From' }
    access  = @{ Secret = 'access-gmail-oauth'; Service = 'access-api'; Mailbox = 'noreply@blokhutdewildert.nl'; FromSetting = 'AccessEmail__From' }
}
$config = $apis[$Api]
$scope = 'https://www.googleapis.com/auth/gmail.send'
$redirect = "http://localhost:$Port"

function Get-EnabledVersions {
    # Newest first.
    $names = & gcloud secrets versions list $config.Secret --project=$Project --filter='state=ENABLED' --sort-by='~createTime' --format='value(name)'
    if ($LASTEXITCODE -ne 0) { throw "Listing the versions of $($config.Secret) failed." }
    @($names | Where-Object { $_ })
}

if (-not $ClientId) { $ClientId = Read-Host 'client_id' }
if (-not $ClientSecret) { $ClientSecret = Read-Host 'client_secret' -AsSecureString }
$clientSecretPlain = [System.Net.NetworkCredential]::new('', $ClientSecret).Password
if (-not $ClientId -or -not $clientSecretPlain) { throw 'client_id and client_secret are required.' }

# The versions that are enabled now: disable them after the new one is verified.
$previous = Get-EnabledVersions

$state = [guid]::NewGuid().ToString('N')
$query = [ordered]@{
    client_id     = $ClientId
    redirect_uri  = $redirect
    response_type = 'code'
    scope         = $scope
    access_type   = 'offline'
    prompt        = 'consent'
    login_hint    = $config.Mailbox
    state         = $state
}
$queryString = ($query.GetEnumerator() | ForEach-Object { "$($_.Key)=$([uri]::EscapeDataString($_.Value))" }) -join '&'
$authUrl = "https://accounts.google.com/o/oauth2/v2/auth?$queryString"

$listener = [System.Net.HttpListener]::new()
$listener.Prefixes.Add("$redirect/")
$listener.Start()
try {
    Write-Host "Sign in as $($config.Mailbox) and allow access."
    if ($NoBrowser) {
        Write-Host "Open this link:`n$authUrl"
    } else {
        Start-Process $authUrl
    }

    $task = $listener.GetContextAsync()
    if (-not $task.Wait(300000)) { throw 'No answer from the browser within 5 minutes.' }
    $context = $task.Result
    $code = $context.Request.QueryString['code']
    $oauthError = $context.Request.QueryString['error']
    $returnedState = $context.Request.QueryString['state']
    $page = [Text.Encoding]::UTF8.GetBytes('<html><body>Done. You can close this tab.</body></html>')
    $context.Response.ContentType = 'text/html; charset=utf-8'
    $context.Response.OutputStream.Write($page, 0, $page.Length)
    $context.Response.Close()
} finally {
    $listener.Stop()
}

if ($oauthError) { throw "Google answered: $oauthError" }
if ($returnedState -ne $state) { throw 'State mismatch, start again.' }
if (-not $code) { throw 'No code in the redirect.' }

try {
    $token = Invoke-RestMethod -Method Post -Uri $TokenEndpoint -Body @{
        grant_type    = 'authorization_code'
        code          = $code
        client_id     = $ClientId
        client_secret = $clientSecretPlain
        redirect_uri  = $redirect
    }
} catch {
    throw "Token exchange failed: $($_.ErrorDetails.Message)"
}

Write-Host "Granted scope: $($token.scope)"
if (-not $token.refresh_token) { throw 'No refresh token received.' }
if ($token.scope -ne $scope) { throw 'Unexpected scope, not uploading.' }

$json = @{ client_id = $ClientId; client_secret = $clientSecretPlain; refresh_token = $token.refresh_token } | ConvertTo-Json -Compress
$json | & gcloud secrets versions add $config.Secret --project=$Project --data-file=-
if ($LASTEXITCODE -ne 0) { throw "Adding a version to $($config.Secret) failed." }
Remove-Variable json, token, clientSecretPlain, code

$current = Get-EnabledVersions
Write-Host "New version of $($config.Secret): $($current[0])"

if (-not $SkipRevision) {
    & gcloud run services update $config.Service --region=$Region --project=$Project "--update-env-vars=$($config.FromSetting)=$($config.Mailbox)"
    if ($LASTEXITCODE -ne 0) { throw "Updating $($config.Service) failed." }
    & gcloud run revisions list "--service=$($config.Service)" --region=$Region --project=$Project --limit=3
}

Write-Host ''
Write-Host 'Next: make one test submission, then check the log for an accepted mail:'
Write-Host "  gcloud logging read `"resource.labels.service_name=$($config.Service) AND textPayload:email`" --project=$Project --freshness=15m --limit=5 --format=`"value(timestamp,textPayload)`""
if ($previous.Count -gt 0) {
    Write-Host 'When it works, disable the old version(s):'
    foreach ($version in $previous) {
        Write-Host "  gcloud secrets versions disable $version --secret=$($config.Secret) --project=$Project"
    }
}
