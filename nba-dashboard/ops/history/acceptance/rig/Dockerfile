FROM netball-rehearsal-worker
RUN apt-get update -qq && apt-get install -y -qq faketime openssl python3 >/dev/null && mv /usr/bin/curl /usr/bin/curl.real && mkdir /c && \
 LD_PRELOAD=/usr/lib/x86_64-linux-gnu/faketime/libfaketime.so.1 FAKETIME="@2015-01-01 00:00:00" openssl req -x509 -newkey rsa:2048 -nodes -days 9000 -subj /CN=api.telegram.org -addext subjectAltName=DNS:api.telegram.org -keyout /c/key.pem -out /c/cert.pem 2>/dev/null && \
 cp /c/cert.pem /usr/local/share/ca-certificates/fake.crt && update-ca-certificates >/dev/null 2>&1 && mkdir -p /run/secrets && echo 123456:REHEARSAL_ONLY > /run/secrets/telegram_token
COPY --chmod=755 curl /usr/bin/curl
COPY fake.py /c/fake.py
ENV LD_PRELOAD=/usr/lib/x86_64-linux-gnu/faketime/libfaketime.so.1 FAKETIME_DONT_RESET=1
