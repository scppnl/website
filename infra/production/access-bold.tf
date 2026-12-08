# Metadata only. The key's value is uploaded by an operator and never stored in
# Terraform state. See "Access API smart locks (Bold)" in infra/README.md.
resource "google_secret_manager_secret" "access_bold_api_key" {
  project   = local.project_id
  secret_id = "access-bold-api-key"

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
