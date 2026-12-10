#import <AppKit/AppKit.h>

void cialloSetHelpMenu(const char *manualTitle, const char *reportTitle)
{
    NSString *manual = [NSString stringWithUTF8String:manualTitle];
    NSString *report = [NSString stringWithUTF8String:reportTitle];
    for (NSMenuItem *item in NSApp.mainMenu.itemArray) {
        NSMenu *menu = item.submenu;
        if ([menu itemWithTitle:manual] && [menu itemWithTitle:report]) {
            if (NSApp.helpMenu != menu) NSApp.helpMenu = menu;
            return;
        }
    }
}
