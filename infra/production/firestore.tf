# The project's one Firestore database. The free tier covers one database per project and
# goes to the first one created, so every collection lives here: do not add a second
# database. The location can never be changed.
#
# APIs reach it over the REST API with their Cloud Run account's token from the metadata
# server. There are no Firebase security rules: browsers have no access, and the APIs are
# authorized by IAM alone.
resource "google_firestore_database" "default" {
  project                 = local.project_id
  name                    = "(default)"
  location_id             = local.region
  type                    = "FIRESTORE_NATIVE"
  database_edition        = "STANDARD"
  delete_protection_state = "DELETE_PROTECTION_ENABLED"

  # Removing this resource from the code only forgets it; the data stays.
  deletion_policy = "ABANDON"

  lifecycle {
    prevent_destroy = true
  }

  depends_on = [google_project_service.apis]
}

locals {
  # Collections whose documents Firestore deletes itself once `expiresAt` has passed. The
  # API that writes a document sets `expiresAt`; deletion follows within about a day.
  firestore_ttl_collections = toset([
    "access-request-board-notifications",
    "access-requests",
    "booking-requests",
    "booking-slots",
  ])

  # APIs (keys of local.apis) that may read and write documents in the database.
  firestore_users = toset([
    "access-api",
    "booking-api",
  ])
}

resource "google_firestore_field" "expires_at" {
  for_each = local.firestore_ttl_collections

  project    = local.project_id
  database   = google_firestore_database.default.name
  collection = each.key
  field      = "expiresAt"

  # An empty block turns off indexing on this field. Nothing queries `expiresAt`, and Google
  # advises against indexing TTL timestamps.
  index_config {}

  ttl_config {}
}

# Firestore has no IAM on a database, so the grant is on the project and the condition
# limits it to this database. terraform-apply may grant only this role (a condition on its
# roles/resourcemanager.projectIamAdmin; see infra/README.md).
resource "google_project_iam_member" "firestore_user" {
  for_each = local.firestore_users

  project = local.project_id
  role    = "roles/datastore.user"
  member  = "serviceAccount:${module.apis[each.key].runtime_service_account_email}"

  condition {
    title       = "firestore-default-database"
    description = "Documents in the (default) Firestore database only."
    expression  = "resource.name == \"projects/${local.project_id}/databases/${google_firestore_database.default.name}\""
  }
}
