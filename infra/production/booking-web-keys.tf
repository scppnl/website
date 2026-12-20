locals {
  # The switch for reservation WebKeys. false deploys the API with WebKeys off: the secret and the KMS key below stay in place.
  # Switching on is a commit that sets this to true, after the test described in infra/README.md ("Booking WebKeys").
  booking_web_keys_enabled = false

  # LargeFrontDoor and SmallFrontDoor are the front door devices of the two buildings, BothFrontDoors the device group with both.
  # Renters have no Bold account: every share goes to the Bold user Receiver, and the renter gets only the link.
  booking_web_key_env = {
    Booking__WebKeys__Enabled        = "true"
    Booking__WebKeys__KmsKey         = google_kms_crypto_key.booking_web_keys.id
    Booking__WebKeys__OrganizationId = "142540"
    Booking__WebKeys__LargeFrontDoor = "162489"
    Booking__WebKeys__SmallFrontDoor = "162680"
    Booking__WebKeys__BothFrontDoors = "18913"
    Booking__WebKeys__Receiver       = "1202155"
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
