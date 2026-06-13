# Vector Resource Management Guide

When running **DispatcherAI**, policy search is grounded via a vector store in Azure Foundry IQ. 
To prevent automatic/runaway resource allocation and help control cloud billing costs, the C# application does **not** automatically upload files or create vector stores on launch. 

Instead, vector stores are managed entirely using two dedicated Python utility scripts:
1. **Bootstrap Script (`Tools/bootstrap_vector_store.py`)**: Creates the vector store, uploads policy files, and caches the ID locally.
2. **Cleanup Script (`Tools/clean_vector_resources.py`)**: Lists, selects, and deletes cloud vector stores and files to stop daily billing.

---

## Prerequisites

1. **Azure CLI**: Install Azure CLI and authenticate:
   ```bash
   az login
   ```
2. **Python Prerequisites**: Install the `azure-identity` package:
   ```bash
   pip install azure-identity
   ```
3. **Project Endpoint**: Ensure the `FOUNDRY_ENDPOINT` environment variable is set:
   ```bash
   export FOUNDRY_ENDPOINT="https://your-foundry-endpoint.openai.azure.com"
   ```

---

## 1. Bootstrapping / Creation (First-time Setup)

Run the bootstrap script to create your vector store, upload the markdown files in the `KnowledgeBase/` directory, and cache the new ID locally so the C# application can use it:

```bash
python Tools/bootstrap_vector_store.py
```

On success, the script will:
- Create a vector store named `dispatcherai-policies` in your Azure project.
- Upload all `.md` files in `KnowledgeBase/` and attach them.
- Output the generated **Vector Store ID**.
- Write the ID to a local `.foundry-vs-id` file in the project root so the C# application picks it up automatically on the next run.

---

## 2. Interactive Cleanup (Cost Control)

To view all active vector stores in your Azure project and delete selected resources to stop daily billing charges:

```bash
python Tools/clean_vector_resources.py
```

This interactive script will:
- List all active vector stores, their IDs, file counts, and sizes in bytes.
- Prompt you to select which store(s) to delete.
- Prompt you to delete the underlying uploaded files associated with those stores (preventing orphaned files from incurring daily storage costs).
- Prompt you to delete the local cached `.foundry-vs-id` file if you want to reset the environment.

---

## 3. Manual CLI Cleanup Fallback (Alternative)

If you prefer to run manual `curl` commands directly without using the Python scripts:

### A. Get access token:
```bash
TOKEN=$(az account get-access-token --resource https://ai.azure.com --query accessToken --output tsv)
```

### B. List vector stores:
```bash
curl -s -X GET "${FOUNDRY_ENDPOINT}/openai/v1/vector_stores" \
  -H "Authorization: Bearer ${TOKEN}" | jq '.data[] | {id: .id, name: .name}'
```

### C. Delete a specific vector store:
```bash
curl -s -X DELETE "${FOUNDRY_ENDPOINT}/openai/v1/vector_stores/<VECTOR_STORE_ID>" \
  -H "Authorization: Bearer ${TOKEN}"
```

### D. List and delete files:
```bash
# List files:
curl -s -X GET "${FOUNDRY_ENDPOINT}/openai/v1/files" \
  -H "Authorization: Bearer ${TOKEN}" | jq '.data[] | {id: .id, filename: .filename}'

# Delete file:
curl -s -X DELETE "${FOUNDRY_ENDPOINT}/openai/v1/files/<FILE_ID>" \
  -H "Authorization: Bearer ${TOKEN}"
```
