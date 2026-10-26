#!/bin/sh
set -eu
# Provisioning and the actual license are supplied by the developer, never a placeholder.
destination="${TARGET_BUILD_DIR}/${UNLOCALIZED_RESOURCES_FOLDER_PATH}/Enterprise.license"
rm -f "$destination"
if [ "$PLATFORM_NAME" != "xros" ]; then exit 0; fi
license_path="${SV_ENTERPRISE_LICENSE_PATH:-${SRCROOT}/Configuration/Enterprise.license}"
if [ ! -f "$license_path" ]; then
    echo "warning: Enterprise license is not configured. Live camera will report unavailable."
    exit 0
fi
if /usr/bin/grep -qi 'placeholder' "$license_path"; then
    echo "error: Enterprise.license is a placeholder. Supply the license used on the device."
    exit 1
fi
mkdir -p "$(dirname "$destination")"
cp "$license_path" "$destination"
