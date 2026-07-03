#import <Foundation/Foundation.h>
#import <dispatch/dispatch.h>
#import <mach/mach_time.h>
#import <IOKit/hidsystem/IOHIDUserDevice.h>

static const uint8_t kGamepadReportDescriptor[] = {
    0x05, 0x01,        /* Usage Page (Generic Desktop) */
    0x09, 0x05,        /* Usage (Game Pad) */
    0xA1, 0x01,        /* Collection (Application) */
    0x15, 0x00,        /*   Logical Minimum (0) */
    0x25, 0x01,        /*   Logical Maximum (1) */
    0x35, 0x00,        /*   Physical Minimum (0) */
    0x45, 0x01,        /*   Physical Maximum (1) */
    0x75, 0x01,        /*   Report Size (1) */
    0x95, 0x08,        /*   Report Count (8) */
    0x05, 0x09,        /*   Usage Page (Button) */
    0x19, 0x01,        /*   Usage Minimum (1) */
    0x29, 0x08,        /*   Usage Maximum (8) */
    0x81, 0x02,        /*   Input (Data,Var,Abs) */
    0x05, 0x01,        /*   Usage Page (Generic Desktop) */
    0x16, 0x01, 0x80,  /*   Logical Minimum (-32767) */
    0x26, 0xFF, 0x7F,  /*   Logical Maximum (32767) */
    0x75, 0x10,        /*   Report Size (16) */
    0x95, 0x06,        /*   Report Count (6) */
    0x09, 0x30,        /*   Usage (X) */
    0x09, 0x31,        /*   Usage (Y) */
    0x09, 0x33,        /*   Usage (Rx) */
    0x09, 0x34,        /*   Usage (Ry) */
    0x09, 0x32,        /*   Usage (Z) */
    0x09, 0x35,        /*   Usage (Rz) */
    0x81, 0x02,        /*   Input (Data,Var,Abs) */
    0xC0               /* End Collection */
};

typedef struct __attribute__((packed)) {
    uint8_t buttons;
    int16_t x;
    int16_t y;
    int16_t rx;
    int16_t ry;
    int16_t z;
    int16_t rz;
} gamepad_report_t;

static int16_t clamp_axis(NSInteger value) {
    if (value > 32767) return 32767;
    if (value < -32767) return -32767;
    return (int16_t)value;
}

static uint64_t mach_time_now(void) {
    return mach_absolute_time();
}

int main(int argc, const char * argv[]) {
    @autoreleasepool {
        NSString *productName = @"DJI RC RM330 Virtual Gamepad";
        if (argc > 1) {
            productName = [NSString stringWithUTF8String:argv[1]];
        }

        NSDictionary *properties = @{
            @kIOHIDReportDescriptorKey: [NSData dataWithBytes:kGamepadReportDescriptor
                                                       length:sizeof(kGamepadReportDescriptor)],
            @kIOHIDProductKey: productName,
            @kIOHIDManufacturerKey: @"OpenAI Lab",
            @kIOHIDVendorIDKey: @0x2CA3,
            @kIOHIDProductIDKey: @0x1024,
            @kIOHIDVersionNumberKey: @1,
            @kIOHIDPrimaryUsagePageKey: @1,
            @kIOHIDPrimaryUsageKey: @5,
            @kIOHIDMaxInputReportSizeKey: @(sizeof(gamepad_report_t)),
        };

        IOHIDUserDeviceRef device = IOHIDUserDeviceCreateWithProperties(kCFAllocatorDefault,
                                                                         (__bridge CFDictionaryRef)properties,
                                                                         0);
        if (!device) {
            fprintf(stderr, "Failed to create IOHIDUserDevice.\n");
            return 1;
        }

        dispatch_queue_t queue = dispatch_queue_create("dji.rc.virtual-gamepad", DISPATCH_QUEUE_SERIAL);
        IOHIDUserDeviceSetDispatchQueue(device, queue);
        IOHIDUserDeviceSetCancelHandler(device, ^{
            fprintf(stderr, "Virtual gamepad cancelled.\n");
            exit(1);
        });
        IOHIDUserDeviceActivate(device);

        fprintf(stderr, "Virtual gamepad active: %s\n", productName.UTF8String);
        fprintf(stderr, "Reading JSONL reports from stdin...\n");

        NSFileHandle *stdinHandle = [NSFileHandle fileHandleWithStandardInput];
        NSData *newlineData = [@"\n" dataUsingEncoding:NSUTF8StringEncoding];
        NSMutableData *buffer = [NSMutableData data];

        while (true) {
            @autoreleasepool {
                NSData *chunk = [stdinHandle availableData];
                if (chunk.length == 0) {
                    break;
                }
                [buffer appendData:chunk];

                while (true) {
                    NSRange range = [buffer rangeOfData:newlineData options:0 range:NSMakeRange(0, buffer.length)];
                    if (range.location == NSNotFound) {
                        break;
                    }

                    NSData *lineData = [buffer subdataWithRange:NSMakeRange(0, range.location)];
                    [buffer replaceBytesInRange:NSMakeRange(0, range.location + 1) withBytes:NULL length:0];
                    if (lineData.length == 0) {
                        continue;
                    }

                    NSError *jsonError = nil;
                    NSDictionary *state = [NSJSONSerialization JSONObjectWithData:lineData options:0 error:&jsonError];
                    if (![state isKindOfClass:[NSDictionary class]]) {
                        const char *message = jsonError.localizedDescription != nil
                            ? jsonError.localizedDescription.UTF8String
                            : "unknown";
                        fprintf(stderr, "Skipping invalid JSON line: %s\n", message);
                        continue;
                    }

                    gamepad_report_t report = {0};
                    uint8_t buttons = 0;
                    if ([state[@"b_rth"] integerValue]) buttons |= 1u << 0;
                    if ([state[@"b_rec"] integerValue]) buttons |= 1u << 1;
                    if ([state[@"b_cam_h"] integerValue]) buttons |= 1u << 2;
                    if ([state[@"b_cam_f"] integerValue]) buttons |= 1u << 3;
                    if ([state[@"b_c1"] integerValue]) buttons |= 1u << 4;
                    if ([state[@"b_c2"] integerValue]) buttons |= 1u << 5;
                    NSInteger mode = [state[@"mode"] integerValue];
                    if (mode == 2) buttons |= 1u << 6; /* Cinema */
                    if (mode == 0) buttons |= 1u << 7; /* Sport */

                    report.buttons = buttons;
                    report.x = clamp_axis([state[@"lh"] integerValue]);
                    report.y = clamp_axis([state[@"lv"] integerValue]);
                    report.rx = clamp_axis([state[@"rh"] integerValue]);
                    report.ry = clamp_axis([state[@"rv"] integerValue]);
                    report.z = clamp_axis([state[@"lw"] integerValue]);
                    report.rz = clamp_axis([state[@"rw"] integerValue]);

                    IOReturn rc = IOHIDUserDeviceHandleReportWithTimeStamp(device,
                                                                          mach_time_now(),
                                                                          (uint8_t *)&report,
                                                                          sizeof(report));
                    if (rc != kIOReturnSuccess) {
                        fprintf(stderr, "Failed to dispatch report: 0x%x\n", rc);
                    }
                }
            }
        }

        IOHIDUserDeviceCancel(device);
        CFRelease(device);
    }

    return 0;
}
