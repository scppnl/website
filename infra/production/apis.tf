locals {
  # One entry per API. To host another API, add an entry (and an import block
  # only if it already exists in Google Cloud).
  #
  # An API without a Turnstile widget (the auth and access APIs) omits secret_id, secret_env_var
  # and turnstile_allowed_hostnames.
  #
  # `image` is used only when a service is first created. CI deploys every later
  # image and Terraform ignores it (see modules/cloud-run-api).
  apis = {
    "contact-api" = {
      additional_env = {
        # The sender depends on the site. The credential belongs to noreply@scpp.nl, so the foundation sender must be a
        # verified "Send mail as" alias of it. ContactEmail__From is read by contact API 1.0.7 and earlier only: remove it once
        # contact API 1.0.8 is deployed.
        ContactEmail__FoundationFrom  = "noreply@blokhutdewildert.nl"
        ContactEmail__AssociationFrom = "noreply@scpp.nl"
        ContactEmail__From            = "noreply@scpp.nl"
        ContactEmail__FoundationTo    = "bestuur@blokhutdewildert.nl"
        ContactEmail__AssociationTo   = "info@scpp.nl"
      }
      additional_secrets = {
        CONTACT_GMAIL_OAUTH_JSON = google_secret_manager_secret.contact_gmail_oauth.secret_id
      }
      image          = "${local.registry_host}/scppnl/contact-api:0.0.3"
      secret_id      = "contact-turnstile-secret-key"
      secret_env_var = "CONTACT_TURNSTILE_SECRET_KEY"
      cors_allowed_origins = [
        "https://scpp-association.de-wildert-penp.workers.dev",
        "https://scpp-foundation.de-wildert-penp.workers.dev",
        "https://scpp.nl",
        "https://blokhutdewildert.nl",
      ]
      turnstile_allowed_hostnames = [
        "scpp-association.de-wildert-penp.workers.dev",
        "scpp-foundation.de-wildert-penp.workers.dev",
        "scpp.nl",
        "blokhutdewildert.nl",
      ]
    }
    "auth-api" = {
      additional_env = {
        Auth__Google__ClientId  = "979979719406-brkpjbj4pal832tvic51rlkqu99m9krd.apps.googleusercontent.com"
        Auth__ApiOrigin         = "https://auth.blokhutdewildert.nl"
        Auth__FrontendOrigin    = "https://blokhutdewildert.nl"
        Auth__PostSignInPath    = "/"
        Auth__AllowedDomains__0 = "scpp.nl"
        Auth__AllowedDomains__1 = "blokhutdewildert.nl"
        # The audience of the access tokens: the gateway's origin, one audience for every API behind it.
        Auth__Tokens__Audience = "https://api.blokhutdewildert.nl"

        # Members of either Workspace group may manage access requests, directly or through nested
        # groups. Each group must exist and carry the Security label to grant the permission.
        Auth__Permissions__0__Name      = "access-requests.manage"
        Auth__Permissions__0__Groups__0 = "stichting@scpp.nl"
        Auth__Permissions__0__Groups__1 = "bestuur@blokhutdewildert.nl"

        # The same groups may manage reservations. It is a permission of its own, so a rental team
        # can replace these groups later by changing only these lines.
        Auth__Permissions__1__Name      = "bookings.manage"
        Auth__Permissions__1__Groups__0 = "stichting@scpp.nl"
        Auth__Permissions__1__Groups__1 = "bestuur@blokhutdewildert.nl"
      }
      additional_secrets = {
        AUTH_GOOGLE_CLIENT_SECRET = google_secret_manager_secret.auth_google_client_secret.secret_id
        AUTH_SESSION_KEYS         = google_secret_manager_secret.auth_session_keys.secret_id
        AUTH_TOKEN_SIGNING_KEYS   = google_secret_manager_secret.auth_token_signing_keys.secret_id
      }
      # Only used when the service is first created; CI deploys every later image.
      image = "us-docker.pkg.dev/cloudrun/container/hello"
      # Only the foundation site: it is the only client, and the API requires its own
      # frontend origin in this list.
      cors_allowed_origins = [
        "https://blokhutdewildert.nl",
      ]
    }
    "access-api" = {
      additional_env = {
        # Tokens come from the auth API, which publishes the keys that verify them.
        Access__Auth__Issuer   = "https://auth.blokhutdewildert.nl"
        Access__Auth__Audience = "https://api.blokhutdewildert.nl"
        # The permission that lets a user manage requests. The auth API maps it to Workspace
        # groups in Auth__Permissions__0__Groups__n.
        Access__ManagePermission = "access-requests.manage"
        # The project whose Firestore database holds the requests (the `access-requests` collection).
        Access__Firestore__ProjectId = local.project_id
        # The mail the API sends (Gmail, as the noreply mailbox): decisions to requesters, new requests to the board.
        AccessEmail__From    = "noreply@blokhutdewildert.nl"
        AccessEmail__ReplyTo = "bestuur@blokhutdewildert.nl"
        AccessEmail__BoardTo = "bestuur@blokhutdewildert.nl"
        # Where the board mail links to: the manager page of the foundation site.
        AccessEmail__ManageUrl = "https://blokhutdewildert.nl/beheer/toegangsaanvragen"
        # The smart locks: an approval gives the requester a Bold share on each lock they asked for.
        # The organization, and the Bold device of each lock (the lock ids are the API's own).
        Bold__OrganizationId                  = "142540"
        Bold__Devices__FrontDoorLargeBuilding = "162489"
        Bold__Devices__FrontDoorSmallBuilding = "162680"
        Bold__Devices__WarehouseInnerDoor     = "128439"
        Bold__Devices__WarehouseOuterDoor     = "162672"
      }
      additional_secrets = {
        ACCESS_GMAIL_OAUTH_JSON = google_secret_manager_secret.access_gmail_oauth.secret_id
        # The Bold API key, as JSON: {"key_id": "...", "secret": "..."}.
        ACCESS_BOLD_API_KEY_JSON = google_secret_manager_secret.access_bold_api_key.secret_id
      }
      # Only used when the service is first created; CI deploys every later image.
      image = "us-docker.pkg.dev/cloudrun/container/hello"
      # Only the foundation site calls this API, from the browser, with a bearer token.
      cors_allowed_origins = [
        "https://blokhutdewildert.nl",
      ]
    }
    "booking-api" = {
      additional_env = merge({
        # Tokens come from the auth API, which publishes the keys that verify them.
        Booking__Auth__Issuer   = "https://auth.blokhutdewildert.nl"
        Booking__Auth__Audience = "https://api.blokhutdewildert.nl"
        # The permission that lets a user manage reservations. The auth API maps it to Workspace
        # groups in Auth__Permissions__1__Groups__n.
        Booking__ManagePermission = "bookings.manage"
        BookingEmail__From        = "noreply@blokhutdewildert.nl"
        BookingEmail__To          = "bestuur@blokhutdewildert.nl"
        # Where the mail to the rental team links to: the reservation page of the foundation site.
        BookingEmail__ManageUrl = "https://blokhutdewildert.nl/beheer/reserveringen"
        # The project whose Firestore database holds the bookings (`booking-requests`) and the
        # dayparts they hold (`booking-slots`).
        Booking__Firestore__ProjectId = local.project_id
        }, local.booking_web_keys_enabled ? local.booking_web_key_env : {}
      )
      additional_secrets = merge({
        BOOKING_GMAIL_OAUTH_JSON = google_secret_manager_secret.booking_gmail_oauth.secret_id
        }, local.booking_web_keys_enabled ? local.booking_web_key_secrets : {}
      )
      image          = "${local.registry_host}/scppnl/booking-api:0.0.3"
      secret_id      = "booking-turnstile-secret-key"
      secret_env_var = "BOOKING_TURNSTILE_SECRET_KEY"
      cors_allowed_origins = [
        "https://scpp-foundation.de-wildert-penp.workers.dev",
        "https://blokhutdewildert.nl",
      ]
      turnstile_allowed_hostnames = [
        "scpp-foundation.de-wildert-penp.workers.dev",
        "blokhutdewildert.nl",
      ]
    }
  }
}

module "apis" {
  source   = "../modules/cloud-run-api"
  for_each = local.apis

  project_id                     = local.project_id
  region                         = local.region
  name                           = each.key
  image                          = each.value.image
  secret_id                      = try(each.value.secret_id, null)
  secret_env_var                 = try(each.value.secret_env_var, null)
  cors_allowed_origins           = each.value.cors_allowed_origins
  turnstile_allowed_hostnames    = try(each.value.turnstile_allowed_hostnames, [])
  deployer_service_account_email = module.github_deployer.service_account_email
  additional_env                 = merge(try(each.value.additional_env, {}), local.telemetry_env)
  additional_secrets             = try(each.value.additional_secrets, {})

  depends_on = [
    google_project_service.apis,
    google_artifact_registry_repository.dockerhub,
  ]
}
