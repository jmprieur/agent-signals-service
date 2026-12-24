# Deploying to your Azure subscription

One command creates everything the service needs in your subscription. Afterwards, you decide who
may send and read signals.

> **Staging deployment verified:** Aspire provisioned the service in Azure Container Apps and
> `/health` returned `Healthy`. Signing in to the deployed MCP endpoint from VS Code has not yet been
> tested end to end ([issue #5](https://github.com/jmprieur/agent-signals-service/issues/5)).

## Before you start

| Need | Why |
| --- | --- |
| The [local prerequisites](local-development.md#prerequisites): .NET 10 SDK and Aspire CLI 17 | To build and deploy |
| Docker Desktop or Podman, **running** | Aspire builds the service's container image on your machine and uploads it. Needed even if you never run the emulators. The image is always built for x64, which is what Azure Container Apps runs, also when you deploy from an ARM64 machine |
| An Azure subscription where you can create resources | For the resources below |
| Permission to create app registrations in that subscription's Microsoft Entra tenant | The service gets its own app registration. Some organizations restrict this; use a tenant where you are allowed to |
| Azure CLI signed in with `az login`, with `az bicep version` working in the same profile | Aspire uses this sign-in and compiles generated infrastructure templates with Azure CLI |

If your Azure CLI is signed in to several accounts, you can keep a separate sign-in for deploying in
one terminal only:

```powershell
$env:AZURE_CONFIG_DIR = "$HOME\.azure-deploy"   # a separate Azure CLI profile, for this terminal only
az login --tenant <tenant id>
$env:Azure__CredentialSource = "AzureCli"       # make Aspire use this sign-in, not another saved one
az account show --query '{tenant:tenantId,subscription:id}' -o table
```

## Deploy

```bash
aspire deploy --apphost src/AgentSignals.AppHost
```

Aspire asks for a tenant, a subscription, a resource group and a region. Choose a specific region such
as `westus2` or `australiaeast`, not a geography such as "Australia". To answer the questions again on
a later run, add `--clear-cache`.

It creates:

| Resource | Purpose |
| --- | --- |
| Azure Container Apps environment, container registry, managed identity | Runs the service, with no stored secrets |
| Storage account with a `signals` container | The archive: every signal, kept permanently. The service's identity can only read and write blobs |
| Azure Data Explorer (Kusto) cluster and `signals` database | Where reports are computed. **Dev/Test size** (one node, no SLA, stops when idle); the main running cost. Change the size in [`AppHost.cs`](../src/AgentSignals.AppHost/AppHost.cs) for production use |
| Microsoft Entra app registration `agent-signals` | Defines who may call the service: app roles `Signals.Write` and `Signals.Read`, and a `Signals.Access` scope for agents running as a signed-in developer |

## After deploying

1. **Let VS Code and the Azure CLI sign in to the service.** Developers may be able to consent
   themselves; if your tenant blocks that, an administrator grants consent once. See
   [Consent for the client applications](access.md#consent-for-the-client-applications).
2. **Give people and agents access.** Nobody can send or read signals until you assign app roles;
   until then, a caller with a valid token gets HTTP 403 (a caller without a token always gets 401).
   See [Who can send and read signals](access.md).
3. **Send a first signal** with your own sign-in. You need the `Signals.Write` role. You also need the
   service's address (the URL of the `api` container app, in the Azure portal) and the application
   (client) ID of the `agent-signals` app registration (Microsoft Entra ID, App registrations):

   ```powershell
   ./samples/Send-Signal.ps1 -ApiUrl https://<service address> -ApiClientId <agent-signals client id> -Path ./samples/signals/execution.json -RunId ([guid]::NewGuid()) -Now
   ```

4. **Connect your agents.** See [Sending signals](sending-signals.md).
5. **To query Kusto yourself**, give your account the Viewer role on the database. See
   [Querying Kusto directly](improving-agents.md#querying-kusto-directly).

## Troubleshooting

| Symptom | Cause | Fix |
| --- | --- | --- |
| `LocationNotAvailableForResourceGroup` | A geography was chosen instead of a region | Deploy again with `--clear-cache` and choose a region such as `australiaeast` |
| "Docker is not running" or "No container runtime detected" | No container runtime running | Start Docker Desktop or Podman (with `ASPIRE_CONTAINER_RUNTIME=podman`) |
| Podman reports a refused socket connection, including during registry login | The Podman machine or its connection is unavailable | On Windows, check `podman machine list`, start a stopped machine with `podman machine start`, and verify `podman info` works before retrying |
| `az bicep build` fails with `PermissionError: [WinError 32]` | Windows reported a file in use during template compilation | After the failed run exits, run `az bicep version` in the deployment profile. If Bicep is missing, run `az bicep install`. If the generated file is still present, retry `az bicep build --file <module.bicep> --stdout` on its own before redeploying |
| "The AppHost is in publish mode and cannot be started with 'aspire run'" | Aspire CLI older than 17 | Install Aspire CLI 17 ([prerequisites](local-development.md#prerequisites)) |
| App registration creation is denied | Your account cannot create app registrations in this tenant | Use a tenant where you can, or ask an administrator |
| Entra rejects `api.preAuthorizedApplications.delegatedPermissionIds` on an older deployment template | The template pre-authorized a client for the scope in the same update that created the scope | Deploy with the updated AppHost, then set up [consent for the client applications](access.md#consent-for-the-client-applications) |
| VS Code doesn't prompt to sign in, or asks to sign in at `https://<service address>/authorize` | The MCP endpoint's sign-in details weren't found | Check that `https://<service address>/.well-known/oauth-protected-resource/mcp` returns the Entra authority and `api://<client id>/Signals.Access` |
| Sign-in shows **Need admin approval**, or fails with `AADSTS65001` | Your tenant doesn't let users consent, and no administrator has consented for the client | [Admin consent](access.md#2-admin-consent-once-for-the-whole-tenant) for VS Code or the Azure CLI |

A failed run can leave resources behind. Before retrying, check the resource group's **Deployments**
in Azure and wait for any in-progress deployments to finish. Kusto took about 14 minutes in staging
and kept provisioning after another step failed. Retry with the same AppHost,
environment, subscription, and resource group so Aspire can reuse successful deployments.
An existing `agent-signals` registration alone does not mean provisioning succeeded: verify its
Application ID URI and `Signals.Access` scope under **Expose an API**.
