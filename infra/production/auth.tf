# Metadata only. Credential values are uploaded by an operator and never stored in
# Terraform state. Cloud Run needs an enabled version of each secret before the
# auth API service is attached to them (see the auth API README).
resource "google_secret_manager_secret" "auth_google_client_secret" {
  project   = local.project_id
  secret_id = "auth-google-client-secret"

  replication {
    user_managed {
      replicas {
        location = local.region
      }
    }
  }

  lifecycle {
    prevent_destroy = true
  }

  depends_on = [google_project_service.apis]
}

resource "google_secret_manager_secret" "auth_session_keys" {
  project   = local.project_id
  secret_id = "auth-session-keys"

  replication {
    user_managed {
      replicas {
        location = local.region
      }
    }
  }

  lifecycle {
    prevent_destroy = true
  }

  depends_on = [google_project_service.apis]
}

# The ES256 key ring that signs the access tokens other APIs verify (a JSON document, see the auth API
# README). Like the secrets above, the value is uploaded by an operator.
resource "google_secret_manager_secret" "auth_token_signing_keys" {
  project   = local.project_id
  secret_id = "auth-token-signing-keys"

  replication {
    user_managed {
      replicas {
        location = local.region
      }
    }
  }

  lifecycle {
    prevent_destroy = true
  }

  depends_on = [google_project_service.apis]
}

# auth.blokhutdewildert.nl serves the auth API from the same site as the foundation website,
# so the session cookie reaches the frontend (run.app is on the Public Suffix List).
#
# Cloud Run only creates a mapping for a verified owner of the domain: the Terraform applier
# must be an Owner of the blokhutdewildert.nl property in Google Search Console. DNS stays in
# Cloudflare: create the records from the `auth_domain_records` output as DNS-only (proxy off),
# or Google cannot issue the certificate. See infra/README.md.
resource "google_cloud_run_domain_mapping" "auth" {
  project  = local.project_id
  location = local.region
  name     = "auth.blokhutdewildert.nl"

  metadata {
    namespace = local.project_id
  }

  spec {
    route_name = module.apis["auth-api"].name
  }

  lifecycle {
    prevent_destroy = true
  }

  depends_on = [google_project_service.apis]
}
