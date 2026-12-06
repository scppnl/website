# Traces. Every API exports its OpenTelemetry traces to Cloud Trace through the Telemetry API
# (OTLP over HTTP, https://telemetry.googleapis.com/v1/traces), authenticated with its Cloud Run
# account's token from the metadata server. The first 2.5 million spans a month are free.
#
# The API turns this on with Telemetry__Enabled and Telemetry__ProjectId (see
# src/shared/api-hosting/README.md). Without them nothing is exported, as in local development.
locals {
  telemetry_env = {
    Telemetry__Enabled   = "true"
    Telemetry__ProjectId = local.project_id
  }
}

# The first role may write traces and nothing else. The Telemetry API also checks
# serviceusage.services.use on the quota project (here, the project of the service account), which
# the second role carries; without it an authenticated export is refused with PERMISSION_DENIED.
# Traces are read in the console with roles/cloudtrace.user, which people need on their own account
# (see infra/README.md). terraform-apply may grant only these roles and the Firestore one (a
# condition on its roles/resourcemanager.projectIamAdmin; see infra/README.md).
resource "google_project_iam_member" "traces_writer" {
  for_each = local.apis

  project = local.project_id
  role    = "roles/telemetry.tracesWriter"
  member  = "serviceAccount:${module.apis[each.key].runtime_service_account_email}"

  depends_on = [google_project_service.apis]
}

resource "google_project_iam_member" "trace_quota_user" {
  for_each = local.apis

  project = local.project_id
  role    = "roles/serviceusage.serviceUsageConsumer"
  member  = "serviceAccount:${module.apis[each.key].runtime_service_account_email}"

  depends_on = [google_project_service.apis]
}
