# Deploying to your Azure subscription

One command creates the service in your subscription. You bring a Kusto database for the reports (a
free one is enough), or let Aspire create a paid one. Afterwards, you decide who may send and read
signals.

> **Cost:** with a free Kusto cluster, Kusto costs nothing; the rest of the deployment costs a few
> dollars a month. Letting Aspire create a paid cluster costs roughly $7 to $8 a day, even when idle.
> See [Costs](#costs).

> **Verified in a test subscription** with both a free cluster and a paid one: `/health` returned
> `Healthy`, and with the free cluster a signal sent with a real token appeared in the `overview`
> report. Signing in from VS Code currently fails because of a VS Code bug; see
> [Troubleshooting](#troubleshooting).

## The short path, with a free Kusto cluster

Once the [prerequisites](#before-you-start) are in place, in one PowerShell terminal:

1. **Create a free Kusto cluster and database**, and copy the cluster URI
   ([step by step](#create-a-free-kusto-cluster)).
2. **Point the deployment at it** ([details](#use-a-free-or-existing-cluster)):

   ```powershell
   $env:Kusto__Deployment = "external"
   $env:ConnectionStrings__signalsdb = "Data Source=https://<cluster>.kusto.windows.net;Initial Catalog=<database>"
   ```

3. **Deploy**, choosing the cluster's region when asked ([details](#deploy)):

   ```bash
   aspire deploy --apphost src/AgentSignals.AppHost
   ```

4. **Let the service use the database.** Until you do, `/health` returns `503 Unhealthy`; that is
   expected. Run one command in the Data Explorer web UI
   ([how](#grant-the-api-access-to-the-external-database)). About a minute later `/health` returns
   `Healthy`, without redeploying.
5. **Give yourself access and send a first signal** ([After deploying](#after-deploying)).
6. **Stop the service between test sessions** ([how](#stopping-and-restarting-between-test-sessions)).

The rest of this page explains each step, the other Kusto choices, and what to do when something
fails.

## Before you start

| Need | Why |
| --- | --- |
| The [local prerequisites](local-development.md#prerequisites): .NET 10 SDK and Aspire CLI 17 | To build and deploy |
| Docker Desktop or Podman, **running** | Aspire builds the service's container image on your machine and uploads it. Needed even if you never run the emulators. With Podman, set `$env:ASPIRE_CONTAINER_RUNTIME = "podman"` in the deployment terminal. The image is always built for x64, which is what Azure Container Apps runs, also when you deploy from an ARM64 machine |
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

## Choose where Kusto comes from

The service computes its reports in a Kusto database. Set `Kusto__Deployment` in the deployment
terminal every time you deploy; deployment stops with an error otherwise. Local runs are unaffected.

| I want to… | `Kusto__Deployment` | Who creates the cluster? | Kusto cost |
| --- | --- | --- | --- |
| Pay nothing for Kusto | `external` | You, [a free cluster](#create-a-free-kusto-cluster) | Nothing |
| Use a cluster my team already has | `external` | It already exists | Whatever it already costs |
| Have Aspire create everything | `paid` | Aspire, [a paid cluster](#have-aspire-create-a-paid-cluster) | About $7 to $8 a day, around the clock |

A free cluster is not a third setting: Aspire cannot create one, so you create it, then deploy with
`external`. With `external`, you also [grant the service access to the database](#grant-the-api-access-to-the-external-database)
after the first deployment. With `paid`, Aspire does that for you.

### Create a free Kusto cluster

No Azure subscription or credit card is needed, only a Microsoft account or a work or school account.

1. Open <https://dataexplorer.azure.com/freecluster> and sign in.
2. Select **Create cluster**, and fill in the dialog:
   - **Cluster display name**: any name, for example `agent-signals`.
   - **Database name**: for example `signals`. Remember it: you need it below.
   - **Select location**: the region closest to your service. Free clusters are available in
     Europe, Asia and North America.
3. Accept the terms of service and select **Create**. This takes a few minutes.
4. When it is ready, open the cluster's overview page and copy the **cluster URI**. It looks like
   `https://<name>.<region>.kusto.windows.net`.

You are automatically an administrator of the new cluster, which is what lets you grant the service
access later. A free cluster has limited capacity, no service level agreement and
[one-year terms](https://learn.microsoft.com/azure/data-explorer/start-for-free); see
[Microsoft's description](https://learn.microsoft.com/azure/data-explorer/start-for-free-web-ui).

### Use a free or existing cluster

For an existing cluster, use or create a database in it, make sure you are a database administrator
there, and copy its cluster URI and the database name. Then, for a free or an existing cluster, set
in the deployment terminal:

```powershell
$env:Kusto__Deployment = "external"
$env:ConnectionStrings__signalsdb = "Data Source=https://<cluster>.kusto.windows.net;Initial Catalog=<database>"
```

The connection string must contain only an HTTPS `Data Source`, the cluster URI with no path, and a
non-empty `Initial Catalog`; do not put credentials in it. Deployment stops with an error otherwise. The deployed service signs in with its Azure managed identity. Aspire
creates no Kusto resources in this mode.

### Have Aspire create a paid cluster

```powershell
$env:Kusto__Deployment = "paid"
```

Aspire provisions a Dev/Test cluster (one node, no SLA) with a `signals` database, and configures the
service's access to it. It bills around the clock; see [Costs](#costs). An existing
`ConnectionStrings__signalsdb` is ignored in this mode.

## Deploy

With the Kusto choice set:

```bash
aspire deploy --apphost src/AgentSignals.AppHost
```

Aspire asks for a tenant, a subscription, a resource group and a region. Choose a specific region such
as `westus2` or `australiaeast`, not a geography such as "Australia". With an external cluster,
choose the cluster's region to keep queries close. To answer the questions again on a later run, add
`--clear-cache`. The deployment took about five minutes in our test with a free cluster.

**To deploy without questions**, for example from a script or an agent that cannot answer prompts,
give the answers as settings in the same terminal and add `--non-interactive`:

```powershell
$env:Azure__TenantId = "<tenant id>"
$env:Azure__SubscriptionId = "<subscription id>"
$env:Azure__ResourceGroup = "<resource group>"
$env:Azure__Location = "<region, for example southcentralus>"
$env:Azure__AllowResourceGroupCreation = "true"   # create the resource group if it doesn't exist
aspire deploy --apphost src/AgentSignals.AppHost --non-interactive
```

It creates:

| Resource | Purpose |
| --- | --- |
| Azure Container Apps environment, container registry, managed identity | Runs the service, with no stored secrets |
| Storage account with a `signals` container | The archive: every signal, kept permanently. The service's identity can only read and write blobs |
| Azure Data Explorer (Kusto) cluster and `signals` database, **only with `paid`** | Where reports are computed. **Dev/Test size** (one node, no SLA); it runs around the clock while deployed. Change the size in [`AppHost.cs`](../src/AgentSignals.AppHost/AppHost.cs) for production use |
| Microsoft Entra app registration `agent-signals` | Defines who may call the service: app roles `Signals.Write` and `Signals.Read`, and a `Signals.Access` scope for agents running as a signed-in developer. It lives in Microsoft Entra ID, not in the resource group, and is reused by later deployments |

### Grant the API access to the external database

Only with `external`. The deployment completes, but until this grant is in place the service cannot
create its tables and `/health` returns `503 Unhealthy`.

1. Find the principal ID of the service's managed identity (`api_identity-…`) and your tenant ID:

   ```powershell
   az identity list -g <resource group> --query "[?starts_with(name, 'api_identity-')].{name:name,principalId:principalId}" -o table
   az account show --query tenantId -o tsv
   ```

2. In the [Azure Data Explorer web UI](https://dataexplorer.azure.com), connect as a database admin,
   select the database, and run:

   ```kusto
   .add database ['<database>'] admins ('aadapp=<principal-id>;<tenant-id>') 'Agent Signals API'
   ```

   Keep the square brackets and quotes around the database name; names with a hyphen, such as
   `agent-signals`, fail without them.
3. Check `https://<service address>/health`. The service retries by itself: it returned `Healthy`
   about a minute after the grant in our test, without redeploying.

Use the identity's **principal ID**, not its client ID, the app registration's client ID or the
registry identity (`env_mi-…`). The service needs the **Database Admin** role because at startup it
creates and updates its tables and functions; it also ingests and queries data. An Azure role
assignment on the cluster is not a database grant. The cluster owner must be able to grant this
identity access; tenant policies can prevent it. Microsoft documents this approach for
[managed identities on free clusters](https://techcommunity.microsoft.com/blog/azuredataexplorer/azure-data-factory-to-adx-free-cluster/3657756).

For a local run against this database, the service signs in as **you**, not as a managed identity;
grant your own account instead: `.add database ['<database>'] admins ('aaduser=<your email>')`. A 403
error from Kusto names the account it rejected.

## After deploying

1. **Let VS Code and the Azure CLI sign in to the service.** Developers may be able to consent
   themselves; if your tenant blocks that, an administrator grants consent once. See
   [Consent for the client applications](access.md#consent-for-the-client-applications).
2. **Give people and agents access.** Nobody can send or read signals until you assign app roles;
   until then, a caller with a valid token gets HTTP 403 (a caller without a token always gets 401).
   To give yourself both roles:

   ```powershell
   $clientId = az ad app list --display-name agent-signals --query "[0].appId" -o tsv
   $me = az ad signed-in-user show --query id -o tsv
   ./scripts/Grant-SignalsRole.ps1 -ApiClientId $clientId -PrincipalObjectId $me -Role Signals.Write
   ./scripts/Grant-SignalsRole.ps1 -ApiClientId $clientId -PrincipalObjectId $me -Role Signals.Read
   ```

   For agents, groups and managed identities, see [Who can send and read signals](access.md).
3. **Send a first signal** with your own sign-in. You also need the service's address: the URL of the
   `api` container app, printed at the end of `aspire deploy` and shown in the Azure portal:

   ```powershell
   ./samples/Send-Signal.ps1 -ApiUrl https://<service address> -ApiClientId $clientId -Path ./samples/signals/execution.json -RunId ([guid]::NewGuid()) -Now
   Invoke-RestMethod "https://<service address>/v1/insights/overview?days=1" -Headers @{ Authorization = "Bearer $(az account get-access-token --scope "api://$clientId/Signals.Access" --query accessToken -o tsv)" }
   ```

   The first command answers `"status": "accepted"`; a few seconds later the second one counts the
   signal.

4. **Connect your agents.** See [Sending signals](sending-signals.md).
5. **To query Kusto yourself**, give your account the Viewer role on the database. See
   [Querying Kusto directly](improving-agents.md#querying-kusto-directly).

## Costs

| Kusto choice | Kusto | Everything else |
| --- | --- | --- |
| `external` with a free cluster | Nothing | A few dollars a month, mostly the container registry (Basic, about $5 a month) |
| `paid` | About $7 to $8 a day, around the clock, even when idle | The same few dollars a month |

To keep costs down between test sessions, [stop the service](#stopping-and-restarting-between-test-sessions),
and with `paid` the cluster too.

**The paid Kusto cluster costs money every hour it runs, used or not.** In a test deployment (West US 2,
pay-as-you-go prices, December 2026) it cost about $19 for 2.5 days, or over $200 a month if left
running. In Azure Cost Management most of it shows up as **Virtual Machines** (the cluster's nodes),
plus a load balancer, disks and a public IP that belong to the cluster. The rest of the deployment
cost a few cents over the same period.

Switching from `paid` to `external` does **not** delete a paid cluster already in the resource
group: it continues to incur charges until stopped or removed separately.

Don't count on the cluster stopping by itself. Azure Data Explorer's
[auto-stop](https://learn.microsoft.com/azure/data-explorer/auto-stop-clusters) only stops a
cluster after 5 days without queries or ingestion, and the service queries Kusto every hour while it
runs, so a deployed service keeps the cluster running.

### Stopping and restarting between test sessions

Stopping deletes nothing: signals stay in the storage account and the Kusto database, and the
address, identity and database grant are kept. Use the Azure CLI that deployed the service and
replace `<resource group>`.

**With `external`**, stop and start only the service. Never stop a Kusto cluster from here: an
existing cluster may serve other applications, and a free cluster has no charge to stop.

```powershell
$api = az resource list -g <resource group> --resource-type Microsoft.App/containerApps --query "[?name=='api'].id | [0]" -o tsv
az resource invoke-action --action stop --ids $api    # stop
az resource invoke-action --action start --ids $api   # restart
```

**With `paid`**, also stop the cluster, which is the main cost. First list the clusters in the
resource group and pick the one your deployment created; the group may contain others:

```powershell
$api = az resource list -g <resource group> --resource-type Microsoft.App/containerApps --query "[?name=='api'].id | [0]" -o tsv
az resource list -g <resource group> --resource-type Microsoft.Kusto/clusters --query "[].{name:name,id:id}" -o table
$kusto = "<id of the cluster your deployment created>"

# Stop: the service first, then the cluster (takes a few minutes)
az resource invoke-action --action stop --ids $api
az resource invoke-action --action stop --ids $kusto

# Restart: the cluster first (several minutes), then the service
az resource invoke-action --action start --ids $kusto
az resource invoke-action --action start --ids $api
```

A stopped cluster may still incur small charges for its storage and network resources.

While the service is stopped, its address answers `404`. After a restart, check
`https://<service address>/health` until it returns `Healthy`; with an external cluster nothing else
is needed, because the database grant is kept. While stopped, the registry (about $5 a month),
storage and the Log Analytics workspace still cost a little. You can also stop and start from the
Azure portal (**Stop** and **Start** on the container app's and the cluster's **Overview** page).

### Starting over

To start a test deployment fresh, first confirm the resource group contains nothing you need.
Deleting it permanently deletes its storage account and archived signals, along with its other
resources. It does not delete a separately created free cluster or the data in that cluster.
Only after confirming that loss is acceptable, delete the group and wait for deletion to finish:

```powershell
az group delete --name <resource group>
```

Then follow the external-cluster setup above and deploy to a new resource group. Grant the new
API identity access again; it is a different identity.

The `agent-signals` app registration lives in Microsoft Entra ID, not in the resource group; delete
it separately (App registrations) if you no longer need it.

## Troubleshooting

| Symptom | Cause | Fix |
| --- | --- | --- |
| `LocationNotAvailableForResourceGroup` | A geography was chosen instead of a region | Deploy again with `--clear-cache` and choose a region such as `australiaeast` |
| "Docker is not running" or "No container runtime detected" | No container runtime running | Start Docker Desktop or Podman (with `ASPIRE_CONTAINER_RUNTIME=podman`) |
| Podman reports a refused socket connection, including during registry login | The Podman machine or its connection is unavailable | On Windows, check `podman machine list`, start a stopped machine with `podman machine start`, and verify `podman info` works before retrying |
| `az bicep build` fails with `PermissionError: [WinError 32]` | Windows reported a file in use during template compilation | After the failed run exits, run `az bicep version` in the deployment profile. If Bicep is missing, run `az bicep install`. If the generated file is still present, retry `az bicep build --file <module.bicep> --stdout` on its own before redeploying |
| "The AppHost is in publish mode and cannot be started with 'aspire run'" | Aspire CLI older than 17 | Install Aspire CLI 17 ([prerequisites](local-development.md#prerequisites)) |
| Deployment says to set `Kusto:Deployment` | No valid cluster choice was supplied | Set `Kusto__Deployment` to `external` or `paid` in the deployment terminal |
| External deployment: `/health` returns `503 Unhealthy` right after deploying | Expected until the API identity has [database access](#grant-the-api-access-to-the-external-database) | Grant access; `/health` turns `Healthy` by itself within about a minute, without redeploying |
| External deployment: `/health` stays unhealthy after the grant | The grant used the wrong ID, the cluster is unreachable, or the database name is wrong | Check the API logs, the connection string, and that the grant uses the API identity's principal ID |
| App registration creation is denied | Your account cannot create app registrations in this tenant | Use a tenant where you can, or ask an administrator |
| Entra rejects `api.preAuthorizedApplications.delegatedPermissionIds` on an older deployment template | The template pre-authorized a client for the scope in the same update that created the scope | Deploy with the updated AppHost, then set up [consent for the client applications](access.md#consent-for-the-client-applications) |
| VS Code doesn't prompt to sign in, or asks to sign in at `https://<service address>/authorize` | The MCP endpoint's sign-in details weren't found | Check that `https://<service address>/.well-known/oauth-protected-resource/mcp` returns the Entra authority and `api://<client id>/Signals.Access` |
| Sign-in shows **Need admin approval**, or fails with `AADSTS65001` | Your tenant doesn't let users consent, and no administrator has consented for the client | [Admin consent](access.md#2-admin-consent-once-for-the-whole-tenant) for VS Code or the Azure CLI |
| VS Code's MCP output shows `AADSTS9010010: The resource parameter provided in the request doesn't match with the requested scopes` | A VS Code bug: it sends the MCP address as the `resource` together with the `api://` scope, which Entra rejects ([microsoft/vscode#321249](https://github.com/microsoft/vscode/issues/321249)). Seen with VS Code Insiders 1.152 | Until VS Code is fixed, [send a token as a header](sending-signals.md#from-an-agent-through-mcp) |

A failed run can leave resources behind. Before retrying, check the resource group's **Deployments**
in Azure and wait for any in-progress deployments to finish. Kusto took about 14 minutes in staging
and kept provisioning after another step failed. Retry with the same AppHost,
environment, subscription, and resource group so Aspire can reuse successful deployments.
An existing `agent-signals` registration alone does not mean provisioning succeeded: verify its
Application ID URI and `Signals.Access` scope under **Expose an API**.
