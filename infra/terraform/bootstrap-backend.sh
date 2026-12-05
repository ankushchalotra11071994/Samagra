#!/usr/bin/env bash
# ─────────────────────────────────────────────────────────────────────
# One-time setup: remote state ke liye Azure Storage banata hai.
#
# Terraform ka state ek hi jagah rehna chahiye, warna pipeline ka
# fresh agent har run pe sochega ki kuch bana hi nahi hai aur
# resource group dobara banane ki koshish karega.
#
# Apne laptop se EK BAAR chalao:
#   az login
#   ./bootstrap-backend.sh
#
# Yeh script idempotent hai - dobara chalane se kuch toota nahi.
# ─────────────────────────────────────────────────────────────────────
set -euo pipefail

# Inhe main.tf ke backend block se match karna ZAROORI hai.
RESOURCE_GROUP="rg-samagra-tfstate"
LOCATION="centralindia"
CONTAINER="tfstate"

# Storage account ka naam poore Azure mein unique hona chahiye
# (3-24 chars, sirf lowercase letters aur digits).
STORAGE_ACCOUNT="${TFSTATE_STORAGE_ACCOUNT:-stsamagratfstate}"

echo "==> Subscription: $(az account show --query '[name, id]' -o tsv | paste -sd' ' -)"

echo "==> Resource group: ${RESOURCE_GROUP}"
az group create \
  --name "${RESOURCE_GROUP}" \
  --location "${LOCATION}" \
  --tags project=samagra env=shared owner=bootstrap purpose=tfstate \
  --output none

echo "==> Storage account: ${STORAGE_ACCOUNT}"
# allow-shared-key-access false => sirf Azure AD se auth hoga, account
# keys se nahi. Isliye main.tf mein use_azuread_auth = true hai.
az storage account create \
  --name "${STORAGE_ACCOUNT}" \
  --resource-group "${RESOURCE_GROUP}" \
  --location "${LOCATION}" \
  --sku Standard_LRS \
  --kind StorageV2 \
  --min-tls-version TLS1_2 \
  --allow-blob-public-access false \
  --allow-shared-key-access false \
  --output none

echo "==> Blob versioning + 30 din ka soft delete (state corrupt ho jaye to wapas mil jaye)"
az storage account blob-service-properties update \
  --account-name "${STORAGE_ACCOUNT}" \
  --resource-group "${RESOURCE_GROUP}" \
  --enable-versioning true \
  --enable-delete-retention true \
  --delete-retention-days 30 \
  --output none

ACCOUNT_ID="$(az storage account show \
  --name "${STORAGE_ACCOUNT}" \
  --resource-group "${RESOURCE_GROUP}" \
  --query id -o tsv)"

# Container banane ke liye bhi data-plane permission chahiye, isliye
# pehle apne aap ko role de do.
CURRENT_USER_ID="$(az ad signed-in-user show --query id -o tsv)"
echo "==> Storage Blob Data Contributor -> signed-in user"
az role assignment create \
  --assignee-object-id "${CURRENT_USER_ID}" \
  --assignee-principal-type User \
  --role "Storage Blob Data Contributor" \
  --scope "${ACCOUNT_ID}" \
  --output none 2>/dev/null || echo "    (pehle se assigned hai, skip)"

echo "==> RBAC propagate hone ka wait (~30s)..."
sleep 30

echo "==> Container: ${CONTAINER}"
az storage container create \
  --name "${CONTAINER}" \
  --account-name "${STORAGE_ACCOUNT}" \
  --auth-mode login \
  --output none

cat <<DONE

─────────────────────────────────────────────────────────────────────
Backend taiyaar hai.

main.tf ka backend block yeh expect karta hai:
  resource_group_name  = "${RESOURCE_GROUP}"
  storage_account_name = "${STORAGE_ACCOUNT}"
  container_name       = "${CONTAINER}"

Agar STORAGE_ACCOUNT ka naam alag use kiya hai to main.tf mein bhi badlo.

AGLE 2 STEP:

1) Local state ko remote pe bhejo (ek baar, isi folder se):

     terraform init -migrate-state

   "yes" bolo jab puche. Isse rg-samagra-dev ka maujooda state
   blob mein chala jayega - resource dobara nahi banega.

2) Pipeline ke service principal ko bhi wahi role do.
   'azure-connection' service connection ka client id Azure DevOps
   mein: Project Settings > Service connections > azure-connection >
   Manage Service Principal se mil jayega.

     SP_CLIENT_ID="<service connection ka application/client id>"
     SP_OBJECT_ID="\$(az ad sp show --id "\${SP_CLIENT_ID}" --query id -o tsv)"

     az role assignment create \\
       --assignee-object-id "\${SP_OBJECT_ID}" \\
       --assignee-principal-type ServicePrincipal \\
       --role "Storage Blob Data Contributor" \\
       --scope "${ACCOUNT_ID}"

   Yeh nahi kiya to pipeline 'terraform init' pe 403 degi.
─────────────────────────────────────────────────────────────────────
DONE
