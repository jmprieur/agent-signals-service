# Deploying to your Azure subscription

Choose where Kusto comes from: **`paid`** (Aspire creates a paid cluster) or **`external`** (you
bring a free or existing cluster). See [Choose Kusto and deploy](#choose-kusto-and-deploy). Aspire
creates the remaining resources in your subscription. Afterwards, you decide who may send and read
signals.

> **Cost:** to pay nothing for Kusto, create a free cluster yourself and deploy with `external`. The
> `paid` choice creates a cluster that bills around the clock, roughly $7 to $8 a day in our test
> even when idle. The remaining Azure resources can still incur small charges. See [Costs](#costs).

> **Verified in a test subscription with both choices.** With a paid cluster and with a free cluster
> (`external`), Aspire provisioned the service in Azure Container Apps and `/health` returned
> `Healthy`. With the free cluster, a signal sent with a real token was accepted and appeared in the
> `overview` report. Signing in to the deployed MCP endpoint from VS Code currently fails with
> `AADSTS9010010` because of a VS Code bug; see [Troubleshooting](#troubleshooting).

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

## Choose Kusto and deploy

The service needs a Kusto database to compute reports. Before deploying, decide where it comes from.
There are **two settings**, and you must choose one every time (deployment stops with an error otherwise):

| Setting (`Kusto__Deployment`) | Who creates the Kusto cluster? | Cost | Use it when |
| --- | --- | --- | --- |
| `paid` | **Aspire creates a new paid cluster** for you | About $7 to $8 a day, around the clock | You want everything created for you and accept the cost |
| `external` | **You do**, before deploying. Aspire creates no cluster | Nothing for a free cluster; whatever your existing cluster costs | You want to use a free cluster, or a cluster you already have |

**A free cluster is not a third setting.** Aspire cannot create one. You create it yourself (it is
free, takes a few minutes and needs no Azure subscription), then deploy with `external` and give the
service its address. `external` works the same for a free cluster and for an existing paid one.

| I want to… | Do this |
| --- | --- |
| Pay nothing for Kusto | Create a free cluster ([Option 1](#option-1-an-existing-cluster-including-a-free-cluster)), then deploy with `external` |
| Use a cluster my team already has | Deploy with `external` ([Option 1](#option-1-an-existing-cluster-including-a-free-cluster)) |
| Have Aspire create everything | Deploy with `paid` ([Option 2](#option-2-provision-a-paid-cluster)) |

With `external`, one extra step is required after the first deployment: give the service permission
on the database ([details below](#grant-the-api-access-to-the-external-database)). Until then it
cannot start. With `paid`, Aspire does this for you.

Set the choice in the same terminal that runs `aspire deploy`. Local runs are unchanged.

### Option 1: an existing cluster, including a free cluster

Use this for a free cluster or any cluster you already have. Aspire creates no Kusto resources.

1. **Get a cluster and a database.**

   *To create a free cluster* (no Azure subscription or credit card needed, only a Microsoft account
   or a work or school account):

   1. Open <https://dataexplorer.azure.com/freecluster> and sign in.
   2. Select **Create cluster**, and fill in the dialog:
      - **Cluster display name**: any name, for example `agent-signals`.
      - **Database name**: for example `signals`. Remember it: you need it below.
      - **Select location**: the region closest to your service. Free clusters are available in
        Europe, Asia and North America.
   3. Accept the terms of service and select **Create**. This takes a few minutes.
   4. When it is ready, open the cluster's overview page and copy the **cluster URI**. It looks like
      `https://<name>.<region>.kusto.windows.net`.

   You are automatically an administrator of the new cluster, which is what lets you grant the
   service access later. A free cluster has limited capacity and no service level agreement; see
   [Microsoft's description](https://learn.microsoft.com/azure/data-explorer/start-for-free-web-ui).

   *To use an existing cluster*, use or create a database in it, and make sure you are a database
   administrator there. Copy its cluster URI and the database name.
2. **Tell the deployment about it.** Set the following in PowerShell, replacing the example values:

   ```powershell
   $env:Kusto__Deployment = "external"
   $env:ConnectionStrings__signalsdb = "Data Source=https://<cluster>.kusto.windows.net;Initial Catalog=<database>"
   ```

   The external connection string must contain only an HTTPS `Data Source` and a non-empty
   `Initial Catalog`; do not put credentials in it. The API uses its Azure managed identity.
3. Run the deployment command below, then grant the API access as described in
   [Grant the API access to the external database](#grant-the-api-access-to-the-external-database).
   The deployment completes, but until the grant is in place the API cannot create its tables and
   `/health` returns `503 Unhealthy`. That is expected. No redeployment is needed after the grant:
   the API retries by itself and `/health` returned `Healthy` about a minute later in our test.

The free cluster has limited capacity, no SLA and [one-year terms](https://learn.microsoft.com/azure/data-explorer/start-for-free).

### Option 2: provision a paid cluster

Use this to have Aspire create a new Azure Data Explorer cluster for you. This is the only option
where Aspire creates a Kusto cluster, and it is billed around the clock. Set this in PowerShell in
the deployment terminal:

```powershell
$env:Kusto__Deployment = "paid"
```

Aspire provisions the paid Dev/Test cluster and configures its database access. This choice incurs
the Kusto costs below. An existing `ConnectionStrings__signalsdb` is ignored in paid mode.

### Deploy

With one of the choices above set:

```bash
aspire deploy --apphost src/AgentSignals.AppHost
```

Aspire asks for a tenant, a subscription, a resource group and a region. Choose a specific region such
as `westus2` or `australiaeast`, not a geography such as "Australia". With an external cluster,
choose the cluster's region to keep queries close. To answer the questions again on a later run, add
`--clear-cache`.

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
| Azure Data Explorer (Kusto) cluster and `signals` database, **only in paid mode** | Where reports are computed. **Dev/Test size** (one node, no SLA); it runs around the clock while deployed. Change the size in [`AppHost.cs`](../src/AgentSignals.AppHost/AppHost.cs) for production use. External mode instead uses the supplied database |
| Microsoft Entra app registration `agent-signals` | Defines who may call the service: app roles `Signals.Write` and `Signals.Read`, and a `Signals.Access` scope for agents running as a signed-in developer |

### Grant the API access to the external database

The API's user-assigned managed identity needs the Kusto **Database Admin** role: at startup it
creates and updates tables and functions, and it also ingests and queries data. An Azure resource
role assignment alone is not the database grant. Microsoft documents this approach for
[managed identities on free clusters](https://techcommunity.microsoft.com/blog/azuredataexplorer/azure-data-factory-to-adx-free-cluster/3657756).

After the identity is created, find its principal ID and tenant ID in the deployment subscription:

```powershell
az identity list -g <resource group> --query "[?starts_with(name, 'api_identity-')].{name:name,principalId:principalId}" -o table
az account show --query tenantId -o tsv
```

In the [Azure Data Explorer web UI](https://dataexplorer.azure.com), connect as a database admin,
select the external database, and run the following management command with those IDs and the
database name substituted:

```kusto
.add database ['<database>'] admins ('aadapp=<principal-id>;<tenant-id>') 'Agent Signals API'
```

Keep the square brackets and quotes around the database name; names with a hyphen, such as
`agent-signals`, fail without them.

For a local run against this database, the API signs in as **you**, not as a managed identity. Grant
your own account instead: `.add database ['<database>'] admins ('aaduser=<your email>')`. A 403
error from Kusto names the account it rejected.

Use the API identity's **principal ID**, not the app registration's client ID or the registry
identity. The cluster owner must be able to grant this identity access; tenant policies can prevent
the grant. Check the API logs for schema initialization errors if `/health` remains unhealthy.
After a grant or permission change, initialization retries automatically.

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

## Costs

**The paid Kusto cluster costs money every hour it runs, used or not.** In a test deployment (West US 2,
pay-as-you-go prices, December 2026) it cost about $19 for 2.5 days, roughly $7 to $8 a day, or over
$200 a month if left running. In Azure Cost Management most of it shows up as **Virtual Machines**
(the cluster's nodes), plus a load balancer, disks and a public IP that belong to the cluster. The
rest of the deployment cost a few cents over the same period; the container registry (Basic) is
about $5 a month.

External mode does not provision a paid Kusto cluster. The free cluster has no cluster charge under
its terms, but storage, Container Apps, the registry and other resources may still incur costs.
Switching to external mode does **not** delete a paid cluster already in the resource group: it
continues to incur charges until stopped or removed separately.

Don't count on the cluster stopping by itself. Azure Data Explorer's
[auto-stop](https://learn.microsoft.com/azure/data-explorer/auto-stop-clusters) only stops a
cluster after 5 days without queries or ingestion, and the service queries Kusto every hour while it
runs, so a deployed service keeps the cluster running.

### Stopping and restarting between test sessions

Stopping deletes nothing: signals stay in the storage account and the Kusto database, and the
address, identity and database grant are kept. Use the Azure CLI that deployed the service and
replace `<resource group>`:

```powershell
$api = az resource list -g <resource group> --resource-type Microsoft.App/containerApps --query "[?name=='api'].id | [0]" -o tsv
$kusto = az resource list -g <resource group> --resource-type Microsoft.Kusto/clusters --query "[0].id" -o tsv   # empty with external

# Stop: the service first, then the paid cluster (paid only; takes a few minutes)
az resource invoke-action --action stop --ids $api
if ($kusto) { az resource invoke-action --action stop --ids $kusto }

# Restart: the paid cluster first (several minutes), then the service
if ($kusto) { az resource invoke-action --action start --ids $kusto }
az resource invoke-action --action start --ids $api
```

| Choice | What to stop | Notes |
| --- | --- | --- |
| `paid` | The `api` container app and the Kusto cluster | The cluster is the main cost. A stopped cluster may still incur small charges for its storage and network resources |
| `external` | Only the `api` container app | There is no cluster in the resource group. A free cluster has no charge to stop; leave it alone |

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
