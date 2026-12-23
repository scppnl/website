output "api_urls" {
  description = "run.app URL of each API. Use these (without /contact or /bookings) as the frontend API base URLs."
  value       = { for name, api in module.apis : name => api.uri }
}

output "github_variable_gcp_workload_identity_provider" {
  description = "Value of the GitHub environment variable GCP_WORKLOAD_IDENTITY_PROVIDER (environment: production)."
  value       = module.github_deployer.workload_identity_provider
}

output "github_variable_gcp_service_account" {
  description = "Value of the GitHub environment variable GCP_SERVICE_ACCOUNT (environment: production)."
  value       = module.github_deployer.service_account_email
}

output "turnstile_secrets" {
  description = "Secrets whose values must be added by hand (gcloud secrets versions add ...)."
  value       = { for name, api in module.apis : name => api.secret_id if api.secret_id != null }
}

output "auth_api_runtime_service_account" {
  description = "Service account of the auth API. A Workspace super admin must assign it the Groups Reader admin role (Admin console > Account > Admin roles) before Auth__Permissions can be used."
  value       = module.apis["auth-api"].runtime_service_account_email
}

output "access_api_runtime_service_account" {
  description = "Service account of the access API. A Workspace super admin must assign it the Groups Reader admin role (Admin console > Account > Admin roles) before a Toegangsbeleid rule that approves automatically (mode auto) can be saved."
  value       = module.apis["access-api"].runtime_service_account_email
}

output "auth_domain_records" {
  description = "DNS records to create in Cloudflare for auth.blokhutdewildert.nl (DNS-only, proxy off)."
  value       = google_cloud_run_domain_mapping.auth.status[0].resource_records
}
