# Samagra infra (Terraform)

Azure resources, `azure-pipelines.yml` ke `Infra` stage se managed.

## Pipeline kaise chalta hai

| Trigger | Kya hota hai |
|---|---|
| `main` pe PR | `fmt -check` (warning), `init`, `validate`, `plan` → plan artifact (`tfplan` + padhne layak `tfplan-txt`) |
| `main` pe push | Wahi plan, phir `TerraformApply` job us **saved plan** ko apply karta hai |

`Infra` stage `Build_DotNet` ke saath parallel chalta hai. `Deploy` dono
par depend karta hai — infra apply fail hua to app deploy nahi hogi.

Apply saved plan file use karta hai, dobara plan nahi banata. Agar plan
aur apply ke beech state badal gaya, terraform jaanbujh ke fail karega.

Terraform version `azure-pipelines.yml` ke `terraformVersion` variable
mein pinned hai (`.azure/steps-install-terraform.yml` use karta hai).

## Pehli baar: 3 one-time steps

Yeh teen cheezein hue bina pipeline `terraform init` pe fail karegi.

### 1. State ke liye storage banao

```bash
az login
cd infra/terraform
./bootstrap-backend.sh
```

Storage account ka naam globally unique hona chahiye. Agar
`stsamagratfstate` taken ho, apna naam do:

```bash
TFSTATE_STORAGE_ACCOUNT=stsamagratf01 ./bootstrap-backend.sh
```

...aur phir `main.tf` ke `backend` block mein bhi wahi naam daalo.

### 2. Local state ko remote pe bhejo

```bash
cd infra/terraform
terraform init -migrate-state
```

`yes` bolo. `rg-samagra-dev` ka maujooda state blob mein chala jayega.
**Yeh skip kiya to pipeline resource group dobara banane ki koshish karegi.**

### 3. Pipeline ke service principal ko state tak access do

Storage account `allow-shared-key-access=false` ke saath banta hai, to
auth Azure AD se hoti hai — pipeline identity ko role chahiye.

Client id: Azure DevOps → Project Settings → Service connections →
`azure-connection` → Manage Service Principal.

```bash
SP_CLIENT_ID="<service connection ka application/client id>"
SP_OBJECT_ID="$(az ad sp show --id "$SP_CLIENT_ID" --query id -o tsv)"

az role assignment create \
  --assignee-object-id "$SP_OBJECT_ID" \
  --assignee-principal-type ServicePrincipal \
  --role "Storage Blob Data Contributor" \
  --scope "$(az storage account show -n stsamagratfstate -g rg-samagra-tfstate --query id -o tsv)"
```

SP ko resources banane ke liye subscription/RG pe **Contributor** bhi
chahiye. Deploy pehle se chal raha hai, to shayad already hai.

## Locally chalana

```bash
az login
cd infra/terraform
terraform init
terraform plan
```

Plan remote state padhta hai, to upar ka step 3 jaisa role tumhare
user pe bhi hona chahiye — `bootstrap-backend.sh` woh de deta hai.

Apply **pipeline se** karo, laptop se nahi — warna state aur repo
alag ho jayenge.

## Files

| File | Kaam |
|---|---|
| `main.tf` | Provider, remote backend, resources |
| `bootstrap-backend.sh` | One-time: state storage banata hai (idempotent) |
| `.terraform.lock.hcl` | Provider version lock — commit kiya hua, pipeline isi ko use karta hai |
| `imported/` | `aztfexport` ka scratch dump, gitignored (unrelated resources + hardcoded subscription id) |

## Dhyaan rakhne ki baatein

- **State commit mat karo.** `.gitignore` `*.tfstate` rokta hai.
- **Backend block ke values secret nahi hain** (koi account key nahi, auth Azure AD se), isliye commit kiye hue hain.
- `key = "samagra.dev.tfstate"` = ek environment. Staging/prod chahiye to alag key (ya workspace) lo, ek hi blob mein sab mat daalo.
- `terraform fmt -check` filhaal **non-blocking** hai — `main.tf` mein thodi stray indentation hai. Ek baar `terraform fmt` chalao, phir `azure-pipelines.yml` se us step ka `continueOnError: true` hata do.
