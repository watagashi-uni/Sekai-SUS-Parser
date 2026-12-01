#define main SusCliMain
#include "main.cpp"
#undef main

// Include the production CLI so option handling is also covered. Compile with
// -I SusToJsonCpp/src and link sus_to_json_core (or build the CMake target).
int main(int argc, char** argv) {
    if (argc != 2) return 2;
    std::ifstream manifest(argv[1]);
    if (!manifest) return 2;
    std::string line;
    while (std::getline(manifest, line)) {
        std::vector<std::string> args{"sus_to_json"};
        std::istringstream row(line);
        std::string value;
        while (std::getline(row, value, '\t')) args.push_back(value);
        std::vector<char*> pointers;
        for (auto& arg : args) pointers.push_back(arg.data());
        std::ostringstream output, errors;
        auto* out = std::cout.rdbuf(output.rdbuf());
        auto* err = std::cerr.rdbuf(errors.rdbuf());
        int code = SusCliMain(static_cast<int>(pointers.size()), pointers.data());
        std::cout.rdbuf(out);
        std::cerr.rdbuf(err);
        if (code == 0) std::cout << "OK\t" << output.str() << std::endl;
        else {
            std::string message = errors.str();
            for (char& c : message) if (c == '\n' || c == '\r') c = ' ';
            std::cout << "ERROR\t" << message << std::endl;
        }
    }
}
