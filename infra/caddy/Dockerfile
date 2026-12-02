# Custom Caddy v2 image with DuckDNS DNS-01 ACME plugin.
# Required because Cudy router UPnP blocks external ports < 1024 (80/443 -> error 718),
# so HTTPS terminates on external :8443 using Let's Encrypt DNS-01 via DuckDNS.
FROM caddy:2-builder AS builder

RUN xcaddy build \
    --output /usr/bin/caddy \
    --with github.com/caddy-dns/duckdns

FROM caddy:2-alpine AS runtime

COPY --from=builder /usr/bin/caddy /usr/bin/caddy

EXPOSE 8443 8444 8445 8446
