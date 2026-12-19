variable "booking_web_key_job_image" {
  description = "Immutable booking API image with a verified Bold WebKey provider. Leave null while preparing the secret and KMS key."
  type        = string
  default     = null

  validation {
    condition     = var.booking_web_key_job_image == null ? true : can(regex("^.+@sha256:[a-f0-9]{64}$", var.booking_web_key_job_image))
    error_message = "The booking WebKey worker image must be pinned to its sha256 digest."
  }
}

locals {
  booking_web_keys_enabled = var.booking_web_key_job_image != null
  booking_web_key_env = {
    Booking__WebKeys__Enabled        = "true"
    Booking__WebKeys__KmsKey         = google_kms_crypto_key.booking_web_keys.id
    Booking__WebKeys__OrganizationId = "142540"
    Booking__WebKeys__LargeFrontDoor = "162489"
    Booking__WebKeys__SmallFrontDoor = "162680"
  }
  booking_web_key_secrets = {
    BOOKING_BOLD_API_KEY_JSON = google_secret_manager_secret.booking_bold_api_key.secret_id
  }
}

# Upload the API credential outside Terraform.
resource "google_secret_manager_secret" "booking_bold_api_key" {
  project   = local.project_id
  secret_id = "booking-bold-api-key"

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

resource "google_kms_key_ring" "booking_web_keys" {
  project  = local.project_id
  name     = "booking-web-keys"
  location = local.region

  depends_on = [google_project_service.apis]
}

resource "google_kms_crypto_key" "booking_web_keys" {
  name     = "reservation-web-key-urls"
  key_ring = google_kms_key_ring.booking_web_keys.id

  lifecycle {
    prevent_destroy = true
  }
}

resource "google_kms_crypto_key_iam_member" "booking_web_keys" {
  crypto_key_id = google_kms_crypto_key.booking_web_keys.id
  role          = "roles/cloudkms.cryptoKeyEncrypterDecrypter"
  member        = "serviceAccount:${module.apis["booking-api"].runtime_service_account_email}"
}

resource "google_cloud_run_v2_job" "booking_web_keys" {
  count               = local.booking_web_keys_enabled ? 1 : 0
  project             = local.project_id
  name                = "booking-web-keys"
  location            = local.region
  deletion_protection = false

  template {
    task_count  = 1
    parallelism = 1

    template {
      service_account = module.apis["booking-api"].runtime_service_account_email
      timeout         = "900s"
      max_retries     = 0

      containers {
        image = var.booking_web_key_job_image
        args  = ["--process-web-keys"]

        dynamic "env" {
          for_each = local.apis["booking-api"].additional_env
          content {
            name  = env.key
            value = env.value
          }
        }

        dynamic "env" {
          for_each = merge(local.apis["booking-api"].additional_secrets, {
            BOOKING_TURNSTILE_SECRET_KEY = local.apis["booking-api"].secret_id
          })
          content {
            name = env.key
            value_source {
              secret_key_ref {
                secret  = env.value
                version = "latest"
              }
            }
          }
        }
      }
    }
  }

  depends_on = [module.apis, google_kms_crypto_key_iam_member.booking_web_keys, google_project_service.apis]
}

resource "google_service_account" "booking_web_key_scheduler" {
  count        = local.booking_web_keys_enabled ? 1 : 0
  project      = local.project_id
  account_id   = "booking-web-key-scheduler"
  display_name = "Schedule reservation WebKey processing"
}

resource "google_cloud_run_v2_job_iam_member" "booking_web_key_scheduler" {
  count    = local.booking_web_keys_enabled ? 1 : 0
  project  = local.project_id
  location = local.region
  name     = google_cloud_run_v2_job.booking_web_keys[0].name
  role     = "roles/run.invoker"
  member   = "serviceAccount:${google_service_account.booking_web_key_scheduler[0].email}"
}

resource "google_cloud_scheduler_job" "booking_web_keys" {
  count       = local.booking_web_keys_enabled ? 1 : 0
  project     = local.project_id
  region      = local.region
  name        = "booking-web-keys"
  description = "Reconcile reservation WebKeys and pending completion emails."
  schedule    = "*/5 * * * *"
  time_zone   = "Etc/UTC"

  http_target {
    http_method = "POST"
    uri         = "https://run.googleapis.com/v2/projects/${local.project_id}/locations/${local.region}/jobs/${google_cloud_run_v2_job.booking_web_keys[0].name}:run"
    body        = base64encode("{}")
    headers     = { "Content-Type" = "application/json" }

    oauth_token {
      service_account_email = google_service_account.booking_web_key_scheduler[0].email
      scope                 = "https://www.googleapis.com/auth/cloud-platform"
    }
  }

  depends_on = [google_cloud_run_v2_job_iam_member.booking_web_key_scheduler, google_project_service.apis]
}
