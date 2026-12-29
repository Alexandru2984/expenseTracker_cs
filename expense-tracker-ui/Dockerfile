# Build stage
FROM node:24-alpine@sha256:deb5d6677935319519001805859a80efb24b45a7e9e291f574809f3b938eba6f AS build
ARG VCS_REF=unknown
ENV BUILD_REVISION=$VCS_REF
WORKDIR /app

COPY package.json package-lock.json ./
RUN npm ci --ignore-scripts

COPY . ./
RUN npm run build

# Distribution stage — thin Alpine image holding compiled assets.
# In production, docker-compose uses this as a one-shot init container to
# populate the Nginx static directory (see deploy.md).
FROM alpine:3.24@sha256:f59abe656b692d901e184be3445e084786602108599d2a51d229c0f5a48c71bf
COPY --from=build /app/dist /app/dist
CMD ["sh", "-c", "cp -r /app/dist/. ${DEST:-/srv} && echo 'UI assets copied.'"]

