#!/usr/bin/env python3
"""
DispatcherAI — Vector Resource Cleanup Utility
Manually lists, selects, and deletes Azure Foundry IQ vector stores and uploaded files
to prevent unwanted cloud billing charges.
"""

import os
import sys
import json
import urllib.request
import urllib.error

# Ensure azure-identity is installed
try:
    from azure.identity import DefaultAzureCredential
except ImportError:
    print("\nError: The 'azure-identity' library is required to run this script.")
    print("Please install it using pip:")
    print("    pip install azure-identity\n")
    sys.exit(1)

def get_bearer_token():
    print("Acquiring Azure AD Access Token...")
    try:
        credential = DefaultAzureCredential()
        # Request token for Azure AI Foundry/OpenAI endpoints scope
        token_obj = credential.get_token("https://ai.azure.com/.default")
        return token_obj.token
    except Exception as e:
        print(f"\nError acquiring token: {e}")
        print("Please verify that you are logged in via the Azure CLI (`az login`).\n")
        sys.exit(1)

def make_request(url, token, method="GET", data=None):
    headers = {
        "Authorization": f"Bearer {token}",
        "Content-Type": "application/json"
    }
    
    req_data = None
    if data is not None:
        req_data = json.dumps(data).encode("utf-8")
        
    req = urllib.request.Request(url, data=req_data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req) as response:
            return response.status, json.loads(response.read().decode("utf-8"))
    except urllib.error.HTTPError as e:
        try:
            err_content = e.read().decode("utf-8")
            return e.code, json.loads(err_content)
        except Exception:
            return e.code, {"error": e.reason}
    except Exception as e:
        return 500, {"error": str(e)}

def find_local_cache_files():
    cache_files = []
    # Scan current workspace recursively
    for root, _, files in os.walk("."):
        if ".foundry-vs-id" in files:
            cache_files.append(os.path.join(root, ".foundry-vs-id"))
    return cache_files

def main():
    print("====================================================")
    print("   DispatcherAI — Vector Resource Cleanup Utility   ")
    print("====================================================")

    # 1. Resolve endpoint
    endpoint = os.environ.get("FOUNDRY_ENDPOINT")
    if not endpoint:
        endpoint = input("Enter your FOUNDRY_ENDPOINT: ").strip()
        if not endpoint:
            print("Error: FOUNDRY_ENDPOINT is required.")
            sys.exit(1)
            
    base_url = endpoint.rstrip("/")

    # 2. Authenticate
    token = get_bearer_token()

    # 3. Retrieve Vector Stores
    vs_url = f"{base_url}/openai/v1/vector_stores"
    print("\nFetching active vector stores...")
    code, resp = make_request(vs_url, token, "GET")
    
    if code != 200:
        print(f"Error fetching vector stores (HTTP {code}): {resp.get('error', resp)}")
        sys.exit(1)

    vector_stores = resp.get("data", [])
    if not vector_stores:
        print("No active vector stores found in the cloud.")
        # Proceed to cache check directly
    else:
        print(f"\nFound {len(vector_stores)} vector store(s):")
        print("-" * 80)
        print(f"{'#':<3} | {'Name':<25} | {'ID':<28} | {'Files':<5} | {'Size (bytes)':<10}")
        print("-" * 80)
        for idx, vs in enumerate(vector_stores, start=1):
            name = vs.get("name") or "<unnamed>"
            vs_id = vs.get("id") or ""
            file_count = vs.get("file_counts", {}).get("total", 0)
            bytes_sz = vs.get("bytes", 0)
            print(f"{idx:<3} | {name[:25]:<25} | {vs_id:<28} | {file_count:<5} | {bytes_sz:<10}")
        print("-" * 80)

        # 4. Prompt Selection
        selection = input("\nEnter numbers of stores to delete (comma-separated, 'all', or 'q' to quit): ").strip().lower()
        if not selection or selection == 'q':
            print("Aborted.")
            sys.exit(0)

        targets = []
        if selection == 'all':
            targets = vector_stores
        else:
            try:
                indices = [int(x.strip()) for x in selection.split(",") if x.strip()]
                for idx in indices:
                    if 1 <= idx <= len(vector_stores):
                        targets.append(vector_stores[idx - 1])
                    else:
                        print(f"Skipping invalid index: {idx}")
            except ValueError:
                print("Invalid input. Aborted.")
                sys.exit(1)

        if not targets:
            print("No stores selected.")
        else:
            # 5. Delete Stores & Attached Files
            print(f"\nYou have selected {len(targets)} vector store(s) for deletion.")
            delete_files_option = input("Do you also want to delete the underlying uploaded files from the cloud? (y/N): ").strip().lower()
            should_delete_files = delete_files_option in ('y', 'yes')

            for vs in targets:
                vs_id = vs.get("id")
                vs_name = vs.get("name")
                print(f"\nProcessing Vector Store '{vs_name}' ({vs_id})...")

                # Retrieve and delete files if selected
                if should_delete_files:
                    files_url = f"{base_url}/openai/v1/vector_stores/{vs_id}/files"
                    f_code, f_resp = make_request(files_url, token, "GET")
                    if f_code == 200:
                        attached_files = f_resp.get("data", [])
                        for f in attached_files:
                            file_id = f.get("id")
                            if file_id:
                                print(f"  -> Deleting file: {file_id}")
                                del_f_url = f"{base_url}/openai/v1/files/{file_id}"
                                d_f_code, d_f_resp = make_request(del_f_url, token, "DELETE")
                                if d_f_code == 200:
                                    print("     File deleted successfully.")
                                else:
                                    print(f"     Failed to delete file {file_id}: HTTP {d_f_code}")
                    else:
                        print(f"  Failed to retrieve files inside vector store: HTTP {f_code}")

                # Delete vector store itself
                del_vs_url = f"{base_url}/openai/v1/vector_stores/{vs_id}"
                d_vs_code, d_vs_resp = make_request(del_vs_url, token, "DELETE")
                if d_vs_code == 200:
                    print(f"  -> Vector store '{vs_name}' deleted successfully.")
                else:
                    print(f"  Failed to delete vector store {vs_id}: HTTP {d_vs_code}")

    # 6. Optional Local Cache File Cleanup
    cache_files = find_local_cache_files()
    if cache_files:
        print("\nFound the following local cache file(s):")
        for cf in cache_files:
            print(f"  - {cf}")
        confirm = input("\nDo you want to delete these local `.foundry-vs-id` cache file(s)? (y/N): ").strip().lower()
        if confirm in ('y', 'yes'):
            for cf in cache_files:
                try:
                    os.remove(cf)
                    print(f"Deleted local cache: {cf}")
                except Exception as e:
                    print(f"Failed to delete local cache {cf}: {e}")

    print("\nCleanup completed!\n")

if __name__ == "__main__":
    main()
