# Adopts the secret container that was created by hand with gcloud, so Terraform takes it
# over instead of failing on "already exists". The first `terraform plan` shows this import
# and the access-api environment change, nothing else.
#
# After the first successful `terraform apply` this file has done its job and can be
# deleted (the secret is then in the state).
import {
  to = google_secret_manager_secret.access_gmail_oauth
  id = "projects/${local.project_id}/secrets/access-gmail-oauth"
}
