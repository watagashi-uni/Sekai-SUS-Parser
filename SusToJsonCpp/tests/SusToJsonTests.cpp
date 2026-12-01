#include "SusToJson.hpp"

#include <iostream>
#include <string>

namespace {

bool TestHexLongChannel() {
    const std::string sus =
        "#REQUEST \"ticks_per_beat 480\"\n"
        "#00002: 4\n"
        "#BPM01: 120\n"
        "#00008: 01\n"
        "#00032f:11\n"
        "#00132f:21\n";

    const std::string json = susjson::ConvertSusToMakerJson(sus);
    if (json.find("\"NoteList\":[]") != std::string::npos) {
        std::cerr << "hex long channel f was ignored\n";
        return false;
    }
    if (json.find("\"previousConnectionId\":-1,\"nextConnectionId\":") == std::string::npos) {
        std::cerr << "hex long channel f was not linked\n";
        return false;
    }
    return true;
}

bool TestNonHexChannelIsRejected() {
    try {
        susjson::ConvertSusToMakerJson("#00032g:11\n#00132g:21\n");
    } catch (const std::exception&) {
        return true;
    }
    std::cerr << "the IPA importer rejects g-z long channels; do not silently drop or accept them\n";
    return false;
}

} // namespace

int main() {
    return TestHexLongChannel() && TestNonHexChannelIsRejected() ? 0 : 1;
}
