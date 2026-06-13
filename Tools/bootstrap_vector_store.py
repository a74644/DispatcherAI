#!/usr/bin/env python3
"""
DispatcherAI — Vector Resource Bootstrapping Utility
Manually creates a vector store, uploads all KnowledgeBase policy markdown files,
and caches the vector store ID locally.
"""

import os
import sys
import json
import uuid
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

def make_request(url, token, method="POST", data=None):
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

def upload_file(url, file_path, token):
    boundary = '----WebKitFormBoundary' + uuid.uuid4().hex
    filename = os.path.basename(file_path)
    
    with open(file_path, 'rb') as f:
        file_content = f.read()
        
    # Construct multipart/form-data payload
    parts = []
    parts.append(f'--{boundary}\r\n'.encode('utf-8'))
    parts.append(f'Content-Disposition: form-data; name="purpose"\r\n\r\nassistants\r\n'.encode('utf-8'))
    
    parts.append(f'--{boundary}\r\n'.encode('utf-8'))
    parts.append(f'Content-Disposition: form-data; name="file"; filename="{filename}"\r\n'.encode('utf-8'))
    parts.append(b'Content-Type: text/plain\r\n\r\n')
    parts.append(file_content)
    parts.append(b'\r\n')
    
    parts.append(f'--{boundary}--\r\n'.encode('utf-8'))
    body = b''.join(parts)
    
    headers = {
        "Authorization": f"Bearer {token}",
        "Content-Type": f"multipart/form-data; boundary={boundary}",
        "Content-Length": str(len(body))
    }
    
    req = urllib.request.Request(url, data=body, headers=headers, method="POST")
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

def main():
    print("====================================================")
    print("  DispatcherAI — Vector Resource Bootstrapping      ")
    print("====================================================")

    # 1. Resolve paths
    script_dir = os.path.dirname(os.path.abspath(__file__))
    project_root = os.path.dirname(script_dir)
    kb_dir = os.path.join(project_root, "KnowledgeBase")

    if not os.path.exists(kb_dir):
        print(f"Error: KnowledgeBase directory not found at: {kb_dir}")
        sys.exit(1)

    # 2. Resolve endpoint
    endpoint = os.environ.get("FOUNDRY_ENDPOINT")
    if not endpoint:
        endpoint = input("Enter your FOUNDRY_ENDPOINT: ").strip()
        if not endpoint:
            print("Error: FOUNDRY_ENDPOINT is required.")
            sys.exit(1)
            
    base_url = endpoint.rstrip("/")

    # 3. Authenticate
    token = get_bearer_token()

    # 4. Create Vector Store
    vs_url = f"{base_url}/openai/v1/vector_stores"
    print("\nCreating vector store 'dispatcherai-policies'...")
    payload = {"name": "dispatcherai-policies"}
    code, resp = make_request(vs_url, token, "POST", payload)
    
    if code != 200:
        print(f"Error creating vector store (HTTP {code}): {resp.get('error', resp)}")
        sys.exit(1)

    vs_id = resp.get("id")
    if not vs_id:
        print(f"Error: Could not retrieve ID from creation response: {resp}")
        sys.exit(1)

    print(f"Vector Store created successfully! ID: {vs_id}")

    # 5. Upload files and attach them
    files_to_upload = [f for f in os.listdir(kb_dir) if f.endswith(".md")]
    if not files_to_upload:
        print(f"Warning: No markdown files found in {kb_dir} to upload.")
    else:
        print(f"Found {len(files_to_upload)} files to upload from KnowledgeBase...")
        
        upload_url = f"{base_url}/openai/v1/files"
        for fn in files_to_upload:
            file_path = os.path.join(kb_dir, fn)
            print(f"  -> Uploading {fn}...")
            
            u_code, u_resp = upload_file(upload_url, file_path, token)
            if u_code != 200:
                print(f"     Failed to upload {fn}: HTTP {u_code} {u_resp.get('error', u_resp)}")
                continue
                
            file_id = u_resp.get("id")
            print(f"     Uploaded successfully. File ID: {file_id}")
            
            # Attach to vector store
            attach_url = f"{base_url}/openai/v1/vector_stores/{vs_id}/files"
            a_code, a_resp = make_request(attach_url, token, "POST", {"file_id": file_id})
            if a_code == 200:
                print(f"     Attached {fn} to vector store.")
            else:
                print(f"     Failed to attach {fn} to vector store: HTTP {a_code} {a_resp.get('error', a_resp)}")

    # 6. Cache the Vector Store ID locally
    print("\nCaching vector store ID...")
    
    # Project Root Cache
    root_cache = os.path.join(project_root, ".foundry-vs-id")
    try:
        with open(root_cache, "w") as f:
            f.write(vs_id)
        print(f"  -> Cached in project root: {root_cache}")
    except Exception as e:
        print(f"  Failed to write project root cache: {e}")

    # Copy to target execution build dirs if present
    for root, _, files in os.walk(project_root):
        parts = root.split(os.sep)
        if "bin" in parts and any(p.startswith("net") for p in parts):
            target_cache = os.path.join(root, ".foundry-vs-id")
            try:
                with open(target_cache, "w") as f:
                    f.write(vs_id)
                print(f"  -> Cached in build directory: {target_cache}")
            except Exception as e:
                pass

    print("\nBootstrapping completed successfully!")
    print(f"Vector Store ID: {vs_id}")
    print("To skip bootstrap detection in subsequent runs, you can set:")
    print(f"    export FOUNDRY_VECTOR_STORE_ID={vs_id}\n")

if __name__ == "__main__":
    main()
