# Home server

A push to Gitea's `main` tests, builds three images, pushes them to the Gitea registry and restarts the
containers over SSH ([deploy.yml](../../.gitea/workflows/deploy.yml)). Replace every `<...>` below.

## Once, in Gitea

Create an empty repository `Personal/Pryvit`.

| Variable | Value |
| --- | --- |
| `SERVER_URL` | Gitea's address, including its subpath |
| `REGISTRY` | the registry host, without `https://` |
| `SITE_URL` | `https://<public-host>/pryvit` |
| `PROD_ENABLED` | `true` once the server is ready; anything else only tests and builds |

| Secret | Value |
| --- | --- |
| `REGISTRY_USER`, `REGISTRY_TOKEN` | a token with package read and write |
| `DEPLOY_HOST`, `DEPLOY_USER`, `DEPLOY_DIR` | the Docker server, its deploy user and that user's folder for Pryvit |
| `DEPLOY_SSH_KEY` | private key of a key pair made for this (`ssh-keygen -t ed25519`) |
| `DEPLOY_KNOWN_HOSTS` | output of `ssh-keyscan -t ed25519 <docker-host>` |

## Once, on the Docker server

1. As the deploy user: create the folder (`chmod 700`), add the public key to `~/.ssh/authorized_keys`. If that user
   is not logged in to the registry yet, `docker login <registry>`. Docker keeps one login per registry, so don't
   replace an existing one with an account that can read less.
2. Put `.env` (from [.env.example](.env.example)) in the folder, `chmod 600`.
3. Put the certificate in the folder, `chmod 644`: the apps run as another user, and the folder keeps
   everyone else out. `AZURE_CERT_FILE` is its full path.
4. Check that the port in `WEB_PORT` is free (`sudo ss -ltn`), and let only the Nginx server reach it:

       sudo iptables -I DOCKER-USER -i <lan-interface> -p tcp -m conntrack --ctdir ORIGINAL --ctorigdstport <port> ! -s <nginx-host> -j DROP
       sudo netfilter-persistent save

   If `netfilter-persistent` is missing: `sudo apt install iptables-persistent`.

## Once, on the Nginx server

In the HTTPS server block. No path after the port: the container expects `/pryvit/`.

    location = /pryvit { return 301 /pryvit/; }

    location ^~ /pryvit/ {
        proxy_pass http://<docker-host>:<port>;
        proxy_set_header Host $host;
    }

Then `sudo nginx -t && sudo systemctl reload nginx`.

## Once, in Entra

Add `<SITE_URL>/` and `<SITE_URL>/redirect.html` as SPA redirect URIs of the client app.

## Database migrations

The pipeline does not run them, and the app's login may not change the schema. Before pushing code with a
new migration, run it with an admin login:

    dotnet ef database update --project src/Infrastructure --startup-project src/API --connection "<admin connection string>"
